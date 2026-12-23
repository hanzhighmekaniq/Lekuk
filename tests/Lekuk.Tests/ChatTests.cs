using System.Net;
using System.Text;
using System.Text.Json;
using Lekuk.Core.Chat;

namespace Lekuk.Tests;

public sealed class ChatTests
{
    private const string Key = "kunci-uji-123";

    private static ChatRequest Request(string model) => new(Key, model, "Jawab singkat.", [new(true, "Halo"), new(false, "Hai"), new(true, "Apa kabar?")]);

    private static IChatBackend Backend(ChatProvider provider, HttpMessageHandler http)
    {
        var client = new HttpClient(http) { Timeout = Timeout.InfiniteTimeSpan };
        return provider switch
        {
            ChatProvider.Claude => new ClaudeBackend(client, "http://uji.lokal"),
            ChatProvider.OpenAi => new ResponsesBackend(client, "http://uji.lokal/v1", true),
            ChatProvider.Gemini => new GeminiBackend(client, "http://uji.lokal/v1beta"),
            _ => new ResponsesBackend(client, "http://uji.lokal/api/v1", false),
        };
    }

    private static async Task<string> Answer(IChatBackend backend, string model = "model-uji", CancellationToken cancel = default)
    {
        var text = new StringBuilder();
        await foreach (string part in backend.AskAsync(Request(model), cancel)) text.Append(part);
        return text.ToString();
    }

    public static string Events(params string[] data) => string.Concat(data.Select(d => $"event: {Kind(d)}\ndata: {d}\n\n"));

    private static string Kind(string data)
    {
        if (data[0] != '{') return "done";
        using var json = JsonDocument.Parse(data);
        return json.RootElement.TryGetProperty("type", out var type) ? type.GetString()! : json.RootElement.GetProperty("event_type").GetString()!;
    }

    private static string Claude(string stop, params string[] texts) => Events(
    [
        """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-6","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":10,"output_tokens":1}}}""",
        """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"rahasia"}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"abc"}}""",
        """{"type":"content_block_stop","index":0}""",
        """{"type":"ping"}""",
        """{"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}""",
        .. texts.Select(t => $$$"""{"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"{{{t}}}"}}"""),
        """{"type":"content_block_stop","index":1}""",
        $$$"""{"type":"message_delta","delta":{"stop_reason":"{{{stop}}}","stop_sequence":null},"usage":{"output_tokens":12}}""",
        """{"type":"message_stop"}""",
    ]);

    [Fact]
    public async Task Claude_streams_text_and_asks_for_fallback_and_low_effort()
    {
        var http = new Server(_ => Server.Ok(Claude("end_turn", "Baik, ", "terima kasih.")));
        Assert.Equal("Baik, terima kasih.", await Answer(Backend(ChatProvider.Claude, http), "claude-opus-5-6"));
        var (request, body) = http.Seen.Single();
        Assert.StartsWith("/v1/messages", request.RequestUri!.PathAndQuery);
        Assert.Contains("server-side-fallback-2026-07-01", string.Join(",", request.Headers.GetValues("anthropic-beta")));
        Assert.Contains(Key, string.Join(" ", request.Headers.SelectMany(h => h.Value)));
        using var json = JsonDocument.Parse(body);
        Assert.Equal("default", json.RootElement.GetProperty("fallbacks").GetString());
        Assert.Equal("low", json.RootElement.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal(["user", "assistant", "user"], json.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString()));
        Assert.False(json.RootElement.TryGetProperty("temperature", out _));
    }

    [Theory]
    [InlineData("claude-haiku-4-5", false, false)]
    [InlineData("claude-sonnet-4-5", false, false)]
    [InlineData("claude-haiku-5-5", true, false)]
    [InlineData("claude-opus-4-8", true, false)]
    [InlineData("claude-sonnet-5-6", true, true)]
    public async Task Claude_sends_only_what_each_model_accepts(string model, bool effort, bool fallback)
    {
        var http = new Server(_ => Server.Ok(Claude("end_turn", "ya")));
        await Answer(Backend(ChatProvider.Claude, http), model);
        using var json = JsonDocument.Parse(http.Seen.Single().Body);
        Assert.Equal(effort, json.RootElement.TryGetProperty("output_config", out _));
        Assert.Equal(fallback, json.RootElement.TryGetProperty("fallbacks", out _));
    }

    [Theory]
    [InlineData("refusal", ChatError.Refused)]
    [InlineData("max_tokens", ChatError.CutOff)]
    public async Task Claude_reports_why_it_stopped(string stop, ChatError error)
    {
        var ex = await Assert.ThrowsAsync<ChatException>(() => Answer(Backend(ChatProvider.Claude, new Server(_ => Server.Ok(Claude(stop, "Sebagian"))))));
        Assert.Equal(error, ex.Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenAi_and_OpenRouter_share_one_format(bool openAi)
    {
        var http = new Server(_ => Server.Ok(": OPENROUTER PROCESSING\n\n" + Events(
            """{"type":"response.created","response":{"id":"r"}}""",
            """{"type":"response.reasoning_summary_text.delta","delta":"rahasia"}""",
            """{"type":"response.output_text.delta","delta":"Kabar "}""",
            """{"type":"response.output_text.delta","delta":"baik."}""",
            """{"type":"response.completed","response":{"id":"r"}}""") + "data: [DONE]\n\n"));
        Assert.Equal("Kabar baik.", await Answer(Backend(openAi ? ChatProvider.OpenAi : ChatProvider.OpenRouter, http)));
        var (request, body) = http.Seen.Single();
        Assert.EndsWith("/v1/responses", request.RequestUri!.AbsolutePath);
        Assert.Equal($"Bearer {Key}", request.Headers.Authorization!.ToString());
        using var json = JsonDocument.Parse(body);
        Assert.Equal(openAi, json.RootElement.TryGetProperty("store", out var store) && !store.GetBoolean());
        Assert.Equal("Jawab singkat.", json.RootElement.GetProperty("instructions").GetString());
        Assert.Equal(["user", "assistant", "user"], json.RootElement.GetProperty("input").EnumerateArray().Select(m => m.GetProperty("role").GetString()));
    }

    [Fact]
    public async Task Gemini_streams_text_without_leaving_the_chat_on_the_server()
    {
        var http = new Server(_ => Server.Ok(Events(
            """{"event_type":"interaction.created","interaction":{"id":"v1"}}""",
            """{"event_type":"step.delta","index":0,"delta":{"type":"thought_summary","content":{"type":"text","text":"rahasia"}}}""",
            """{"event_type":"step.delta","index":1,"delta":{"type":"text","text":"Baik "}}""",
            """{"event_type":"step.delta","index":1,"delta":{"type":"text","text":"saja."}}""",
            """{"event_type":"interaction.completed","interaction":{"id":"v1","status":"completed"}}""", "[DONE]")));
        Assert.Equal("Baik saja.", await Answer(Backend(ChatProvider.Gemini, http)));
        var (request, body) = http.Seen.Single();
        Assert.DoesNotContain(Key, request.RequestUri!.ToString());
        Assert.Equal(Key, request.Headers.GetValues("x-goog-api-key").Single());
        using var json = JsonDocument.Parse(body);
        Assert.False(json.RootElement.GetProperty("store").GetBoolean());
        Assert.Equal(["user_input", "model_output", "user_input"], json.RootElement.GetProperty("input").EnumerateArray().Select(m => m.GetProperty("type").GetString()));
    }

    // Isi galat disalin dari balasan server sungguhan (kunci palsu) atau dari dokumentasi resminya.
    [Theory]
    [InlineData(ChatProvider.Claude, 401, """{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"},"request_id":"r"}""", ChatError.BadKey)]
    [InlineData(ChatProvider.Claude, 402, """{"type":"error","error":{"type":"billing_error","message":"x"}}""", ChatError.NoCredit)]
    [InlineData(ChatProvider.Claude, 403, """{"type":"error","error":{"type":"permission_error","message":"x"}}""", ChatError.Forbidden)]
    [InlineData(ChatProvider.Claude, 404, """{"type":"error","error":{"type":"not_found_error","message":"model: x"}}""", ChatError.ModelNotFound)]
    [InlineData(ChatProvider.Claude, 413, """{"type":"error","error":{"type":"request_too_large","message":"x"}}""", ChatError.TooLong)]
    [InlineData(ChatProvider.Claude, 429, """{"type":"error","error":{"type":"rate_limit_error","message":"x"}}""", ChatError.RateLimited)]
    [InlineData(ChatProvider.Claude, 529, """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""", ChatError.Overloaded)]
    [InlineData(ChatProvider.Claude, 500, """{"type":"error","error":{"type":"api_error","message":"x"}}""", ChatError.Overloaded)]
    [InlineData(ChatProvider.OpenAi, 401, """{"error":{"message":"Incorrect API key provided","type":"invalid_request_error","param":null,"code":"invalid_api_key"}}""", ChatError.BadKey)]
    [InlineData(ChatProvider.OpenAi, 429, """{"error":{"message":"x","type":"insufficient_quota","code":"credit_balance_exhausted"}}""", ChatError.NoCredit)]
    [InlineData(ChatProvider.OpenAi, 429, """{"error":{"message":"x","type":"insufficient_quota","code":"project_spend_limit_exceeded"}}""", ChatError.NoCredit)]
    [InlineData(ChatProvider.OpenAi, 429, """{"error":{"message":"x","type":"rate_limit_error","code":"slow_down"}}""", ChatError.RateLimited)]
    [InlineData(ChatProvider.OpenAi, 404, """{"error":{"message":"x","type":"invalid_request_error","code":"model_not_found"}}""", ChatError.ModelNotFound)]
    [InlineData(ChatProvider.OpenAi, 503, "<html>sibuk</html>", ChatError.Overloaded)]
    [InlineData(ChatProvider.Gemini, 400, """{"error":{"code":400,"message":"API key not valid. Please pass a valid API key.","status":"INVALID_ARGUMENT","details":[{"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"API_KEY_INVALID","domain":"googleapis.com"}]}}""", ChatError.BadKey)]
    [InlineData(ChatProvider.Gemini, 401, """{"error":{"code":"authentication","message":"x"}}""", ChatError.BadKey)]
    [InlineData(ChatProvider.Gemini, 402, """{"error":{"code":"payment_required","message":"x"}}""", ChatError.NoCredit)]
    [InlineData(ChatProvider.Gemini, 429, """{"error":{"code":"quota_exceeded","message":"x"}}""", ChatError.NoCredit)]
    [InlineData(ChatProvider.Gemini, 429, """{"error":{"code":"rate_limit_exceeded","message":"x"}}""", ChatError.RateLimited)]
    [InlineData(ChatProvider.Gemini, 400, """{"error":{"code":"invalid_request","message":"Nilai salah"}}""", ChatError.Unknown)]
    [InlineData(ChatProvider.OpenRouter, 401, """{"error":{"message":"Missing Authentication header","code":401}}""", ChatError.BadKey)]
    [InlineData(ChatProvider.OpenRouter, 402, """{"error":{"message":"x","code":402}}""", ChatError.NoCredit)]
    [InlineData(ChatProvider.OpenRouter, 408, """{"error":{"message":"x","code":408}}""", ChatError.Timeout)]
    [InlineData(ChatProvider.OpenRouter, 502, """{"error":{"message":"x","code":502}}""", ChatError.Overloaded)]
    public async Task Failures_are_told_apart(ChatProvider provider, int status, string body, ChatError expected)
    {
        var ex = await Assert.ThrowsAsync<ChatException>(() => Answer(Backend(provider, new Server(_ => Server.Reply(status, body)))));
        Assert.Equal(expected, ex.Error);
        if (body.Contains("Nilai salah")) Assert.Equal("Nilai salah", ex.Detail);
    }

    [Theory]
    [InlineData(ChatProvider.Claude, """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""", ChatError.Overloaded)]
    [InlineData(ChatProvider.OpenAi, """{"type":"error","code":"server_error","message":"x"}""", ChatError.Overloaded)]
    [InlineData(ChatProvider.OpenRouter, """{"type":"response.failed","response":{"error":{"code":"rate_limit_exceeded","message":"x"}}}""", ChatError.RateLimited)]
    [InlineData(ChatProvider.OpenAi, """{"type":"response.incomplete","response":{"incomplete_details":{"reason":"max_output_tokens"}}}""", ChatError.CutOff)]
    [InlineData(ChatProvider.OpenAi, """{"type":"response.refusal.delta","delta":"Maaf"}""", ChatError.Refused)]
    [InlineData(ChatProvider.Gemini, """{"event_type":"error","error":{"code":"safety","message":"x"}}""", ChatError.Refused)]
    [InlineData(ChatProvider.Gemini, """{"event_type":"error","error":{"code":"service_unavailable","message":"x"}}""", ChatError.Overloaded)]
    public async Task Failures_in_the_middle_of_an_answer_are_reported(ChatProvider provider, string data, ChatError expected)
    {
        var ex = await Assert.ThrowsAsync<ChatException>(() => Answer(Backend(provider, new Server(_ => Server.Ok(Events(data))))));
        Assert.Equal(expected, ex.Error);
    }

    [Theory]
    [InlineData(ChatProvider.Claude)]
    [InlineData(ChatProvider.OpenAi)]
    [InlineData(ChatProvider.Gemini)]
    public async Task No_network_and_slow_network_are_told_apart(ChatProvider provider)
    {
        var offline = await Assert.ThrowsAsync<ChatException>(() => Answer(Backend(provider, new Server(_ => throw new HttpRequestException("putus")))));
        Assert.Equal(ChatError.Offline, offline.Error);
        var slow = await Assert.ThrowsAsync<ChatException>(() => Answer(Backend(provider, new Server(_ => throw new TaskCanceledException()))));
        Assert.Equal(ChatError.Timeout, slow.Error);
    }

    [Theory]
    [InlineData(ChatProvider.Claude)]
    [InlineData(ChatProvider.OpenAi)]
    [InlineData(ChatProvider.Gemini)]
    public async Task Stopping_ends_a_running_answer(ChatProvider provider)
    {
        string first = provider switch
        {
            ChatProvider.Claude => Claude("end_turn", "Mulai").Split("event: content_block_stop\ndata: {\"type\":\"content_block_stop\",\"index\":1}")[0],
            ChatProvider.Gemini => Events("""{"event_type":"step.delta","index":1,"delta":{"type":"text","text":"Mulai"}}"""),
            _ => Events("""{"type":"response.output_text.delta","delta":"Mulai"}"""),
        };
        using var stop = new CancellationTokenSource();
        var backend = Backend(provider, new Server(_ => new(HttpStatusCode.OK) { Content = new StreamContent(new Endless(first)) { Headers = { { "Content-Type", "text/event-stream" } } } }));
        var parts = new List<string>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (string part in backend.AskAsync(Request("model-uji"), stop.Token)) { parts.Add(part); stop.Cancel(); }
        }).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["Mulai"], parts);
    }

    [Fact]
    public async Task Model_lists_keep_only_chat_models()
    {
        var claude = await Backend(ChatProvider.Claude, new Server(_ => Server.Ok("""{"data":[{"type":"model","id":"claude-opus-5-6","display_name":"Claude Opus 5.6","created_at":"2026-01-01T00:00:00Z"}],"has_more":false,"first_id":"a","last_id":"a"}""", "application/json"))).ModelsAsync(Key, default);
        Assert.Equal([new("claude-opus-5-6", "Claude Opus 5.6")], claude);

        var openAi = await Backend(ChatProvider.OpenAi, new Server(_ => Server.Ok("""{"data":[{"id":"gpt-5.4","created":10},{"id":"gpt-6.2-sol","created":200},{"id":"gpt-image-2.6-flare","created":300},{"id":"text-embedding-3-large","created":5},{"id":"gpt-realtime-2.1","created":7},{"id":"o3","created":3}]}"""))).ModelsAsync(Key, default);
        Assert.Equal(["gpt-6.2-sol", "gpt-5.4", "o3"], openAi.Select(m => m.Id));

        var gemini = await Backend(ChatProvider.Gemini, new Server(_ => Server.Ok("""{"models":[{"name":"models/gemini-helium","displayName":"Gemini Helium"},{"name":"models/gemini-live-1"},{"name":"models/gemini-embedding-2"},{"name":"models/lyria-4"}]}"""))).ModelsAsync(Key, default);
        Assert.Equal([new("gemini-helium", "Gemini Helium")], gemini);

        var router = new Server(r => r.RequestUri!.AbsolutePath.EndsWith("/key") ? Server.Ok("""{"data":{"limit":null}}""") : Server.Ok("""{"data":[{"id":"openrouter/auto","name":"Auto Router","created":1,"architecture":{"output_modalities":["text","image"]}},{"id":"a/b","name":"B","created":3,"architecture":{"output_modalities":["text"]}},{"id":"a/b:batch","name":"B batch","created":4,"architecture":{"output_modalities":["text"]}},{"id":"a/c:free","name":"C gratis","created":2,"architecture":{"output_modalities":["text"]}},{"id":"a/gambar","name":"G","created":9,"architecture":{"output_modalities":["text","image"]}}]}"""));
        Assert.Equal(["a/b", "a/c:free", "openrouter/auto"], (await Backend(ChatProvider.OpenRouter, router).ModelsAsync(Key, default)).Select(m => m.Id));
    }

    [Fact]
    public async Task OpenRouter_key_is_checked_because_its_model_list_is_public()
    {
        var router = new Server(r => r.RequestUri!.AbsolutePath.EndsWith("/key") ? Server.Reply(401, """{"error":{"message":"Missing Authentication header","code":401}}""") : Server.Ok("""{"data":[]}"""));
        var ex = await Assert.ThrowsAsync<ChatException>(() => Backend(ChatProvider.OpenRouter, router).ModelsAsync(Key, default));
        Assert.Equal(ChatError.BadKey, ex.Error);
    }

    [Fact]
    public void Conversation_sends_only_answered_questions_as_context()
    {
        var talk = new Conversation();
        Assert.Empty(talk.Turns());
        talk.Ask(" Satu ", "A");
        Assert.True(talk.IsBusy);
        talk.Append("Jawaban ");
        talk.Append("satu\n");
        talk.Finish();
        Assert.Equal(AnswerState.Done, talk.Last!.State);
        talk.Append("terlambat");
        Assert.Equal("Jawaban satu\n", talk.Last.Answer);

        talk.Ask("Dua", "A");
        talk.Fail(ChatError.Offline);
        talk.Ask("Tiga", "A");
        talk.Append("ditolak di tengah");
        talk.Fail(ChatError.Refused);
        Assert.Equal("", talk.Last!.Answer);
        Assert.Equal([new(true, "Satu"), new(false, "Jawaban satu"), new(true, "Tiga")], talk.Turns());

        talk.Retry("B");
        Assert.Equal(("Tiga", "B", 3), (talk.Last!.Question, talk.Last.Model, talk.Entries.Count));
        Assert.Null(talk.Retry("C")); // masih menunggu jawaban
        talk.Append("Sebagian");
        talk.Stop();
        Assert.Equal((AnswerState.Stopped, "Sebagian"), (talk.Last!.State, talk.Last.Answer));
        talk.Ask("Empat", "B");
        talk.Finish(); // selesai tanpa isi berarti gagal
        Assert.Equal(AnswerState.Failed, talk.Last!.State);
    }

    [Fact]
    public void Long_conversations_send_only_recent_turns()
    {
        var talk = new Conversation();
        for (int i = 0; i < 50; i++) { talk.Ask($"t{i}", "A"); talk.Append($"j{i}"); talk.Finish(); }
        talk.Ask("akhir", "A");
        var turns = talk.Turns();
        Assert.Equal(61, turns.Count);
        Assert.Equal("t20", turns[0].Text);
        Assert.True(turns[0].FromUser);
    }

    [Fact]
    public void Markdown_blocks_are_read_line_by_line()
    {
        var blocks = Markdown.Parse("## Judul ##\nBaris satu\nbaris dua\n\n- butir **tebal**\n  lanjutan\n  - anak\n1. pertama\n2) kedua\n> kutipan\n> lagi\n---\n```csharp\nvar x = 1;\n\n  y();\n```\nselesai");
        Assert.Equal(
        [
            new(BlockKind.Heading, "Judul", 2), new(BlockKind.Paragraph, "Baris satu\nbaris dua"),
            new(BlockKind.Bullet, "butir **tebal**\nlanjutan"), new(BlockKind.Bullet, "anak", 1),
            new(BlockKind.Number, "pertama", 0, "1."), new(BlockKind.Number, "kedua", 0, "2."),
            new(BlockKind.Quote, "kutipan\nlagi"), new(BlockKind.Rule, ""),
            new(BlockKind.Code, "var x = 1;\n\n  y();", 0, "csharp"), new(BlockKind.Paragraph, "selesai"),
        ], blocks);
    }

    [Theory]
    [InlineData("```js\nlet a", BlockKind.Code, "let a")] // belum selesai ditulis
    [InlineData("**tebal belum", BlockKind.Paragraph, "**tebal belum")]
    [InlineData("| A | B |\n|---|---|\n| 1 | dua |", BlockKind.Code, "A  B\n1  dua")]
    [InlineData("-5 derajat", BlockKind.Paragraph, "-5 derajat")]
    public void Markdown_survives_unfinished_and_odd_text(string text, BlockKind kind, string content)
    {
        var block = Assert.Single(Markdown.Parse(text));
        Assert.Equal((kind, content), (block.Kind, block.Text));
    }

    [Fact]
    public void Markdown_spans()
    {
        Assert.Equal([new("Pakai "), new("a_b_c", Code: true), new(", "), new("penting ", Bold: true), new("x()", Bold: true, Code: true), new(" dan "), new("miring", Italic: true), new(".")],
            Markdown.Inline("Pakai `a_b_c`, **penting `x()`** dan *miring*."));
        Assert.Equal([new("Lihat "), new("situs", Link: "https://contoh.id/a?b=1"), new(" atau "), new("https://contoh.id/x", Link: "https://contoh.id/x"), new(".")],
            Markdown.Inline("Lihat [situs](https://contoh.id/a?b=1) atau https://contoh.id/x."));
        Assert.Equal([new("2 * 3 * 4 dan nama_file_ini")], Markdown.Inline("2 * 3 * 4 dan nama_file_ini"));
        Assert.Equal([new("[x](javascript:alert(1))")], Markdown.Inline("[x](javascript:alert(1))"));
    }

    [Fact]
    public void Every_failure_has_an_explanation_and_prompt_holds_no_personal_data()
    {
        foreach (var error in Enum.GetValues<ChatError>()) Assert.NotEmpty(ChatText.Explain(error, "Claude", "m"));
        string prompt = ChatText.System(new DateTime(2026, 12, 24), "Panggil saya Kapten");
        Assert.Contains("2026-12-24", prompt);
        Assert.EndsWith("Panggil saya Kapten", prompt);
        Assert.DoesNotContain(Environment.UserName, ChatText.System(DateTime.Today, ""), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Seen { get; } = [];

        public static HttpResponseMessage Ok(string body, string type = "text/event-stream") => Reply(200, body, type);
        public static HttpResponseMessage Reply(int status, string body, string type = "application/json") => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, type) };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Seen.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancel)));
            return reply(request);
        }
    }

    /// <summary>Mengirim isinya lalu diam, seperti jawaban yang belum selesai.</summary>
    private sealed class Endless(string start) : MemoryStream(Encoding.UTF8.GetBytes(start))
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default)
        {
            int read = await base.ReadAsync(buffer, cancel);
            if (read == 0) await Task.Delay(Timeout.Infinite, cancel);
            return read;
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancel) => ReadAsync(buffer.AsMemory(offset, count), cancel).AsTask();
    }
}
