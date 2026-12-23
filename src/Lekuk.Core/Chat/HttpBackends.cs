using System.Net;
using System.Net.Http.Headers;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lekuk.Core.Chat;

/// <summary>Bagian yang sama untuk penyedia yang dipanggil langsung lewat HTTP dan Server-Sent Events.</summary>
public abstract class HttpBackend(HttpClient http) : IChatBackend
{
    protected abstract HttpRequestMessage Question(ChatRequest request);
    protected abstract HttpRequestMessage ModelList(string key);
    /// <summary>Untuk penyedia yang daftar modelnya terbuka untuk umum, jadi tidak membuktikan kuncinya sah.</summary>
    protected virtual HttpRequestMessage? KeyCheck(string key) => null;
    /// <returns>Potongan teks dari satu kejadian, atau null bila tidak ada.</returns>
    /// <exception cref="ChatException" />
    protected abstract string? Text(JsonElement data);
    protected abstract IEnumerable<ChatModel> Models(JsonElement data);

    public async IAsyncEnumerable<string> AskAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken cancel)
    {
        using var message = Question(request);
        using var response = await SendAsync(message, cancel);
        await using var stream = await Guard(() => response.Content.ReadAsStreamAsync(cancel), cancel);
        await using var events = SseParser.Create(stream).EnumerateAsync(cancel).GetAsyncEnumerator(cancel);
        while (await Guard(() => events.MoveNextAsync().AsTask(), cancel))
        {
            string data = events.Current.Data;
            if (data.Length == 0 || data == "[DONE]") continue;
            string? text;
            try { using var json = JsonDocument.Parse(data); text = Text(json.RootElement); }
            catch (JsonException) { continue; }
            if (text is { Length: > 0 }) yield return text;
        }
    }

    public async Task<IReadOnlyList<ChatModel>> ModelsAsync(string key, CancellationToken cancel)
    {
        if (KeyCheck(key) is { } check) using (check) (await SendAsync(check, cancel)).Dispose();
        using var message = ModelList(key);
        using var response = await SendAsync(message, cancel);
        string text = await Guard(() => response.Content.ReadAsStringAsync(cancel), cancel);
        try { using var json = JsonDocument.Parse(text); return [.. Models(json.RootElement).DistinctBy(m => m.Id)]; }
        catch (JsonException) { throw new ChatException(ChatError.Unknown); }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancel)
    {
        var response = await Guard(() => http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancel), cancel);
        if (response.IsSuccessStatusCode) return response;
        using (response) throw Failure(response.StatusCode, await Guard(() => response.Content.ReadAsStringAsync(cancel), cancel));
    }

    private static async Task<T> Guard<T>(Func<Task<T>> action, CancellationToken cancel)
    {
        try { return await action(); }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { throw new ChatException(ChatError.Offline); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new ChatException(ChatError.Timeout); }
    }

    public static ChatException Failure(HttpStatusCode status, string body)
    {
        string code = "", detail = "";
        try
        {
            using var json = JsonDocument.Parse(body);
            // Sebagian server membungkus galatnya dalam array satu isi.
            var root = json.RootElement.ValueKind == JsonValueKind.Array && json.RootElement.GetArrayLength() > 0 ? json.RootElement[0] : json.RootElement;
            (code, detail) = Error(root);
        }
        catch (JsonException) { }
        return new(Classify((int)status, code), detail);
    }

    protected static (string Code, string Message) Error(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var error)) error = root;
        if (error.ValueKind != JsonValueKind.Object) return ("", error.ValueKind == JsonValueKind.String ? error.GetString()! : "");
        // Gemini memberi kode 400 untuk kunci yang salah; alasan sebenarnya ada di rinciannya.
        string reason = error.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Array
            ? details.EnumerateArray().Select(d => Value(d, "reason")).FirstOrDefault(r => r.Length > 0) ?? "" : "";
        string code = reason.Length > 0 ? reason : Value(error, "code");
        return (code.Length > 0 ? code : Value(error, "type"), Value(error, "message"));
    }

    protected static ChatError Classify(int status, string code) => (status, code) switch
    {
        (402, _) or (_, "payment_required" or "quota_exceeded" or "insufficient_quota") => ChatError.NoCredit,
        (_, "credit_balance_exhausted") or (_, "402") => ChatError.NoCredit,
        _ when code.EndsWith("_limit_exceeded", StringComparison.Ordinal) && code != "rate_limit_exceeded" => ChatError.NoCredit,
        (401, _) or (_, "authentication" or "401" or "API_KEY_INVALID" or "invalid_api_key") => ChatError.BadKey,
        (403, _) or (_, "permission_denied" or "403") => ChatError.Forbidden,
        (404, _) or (_, "model_not_found" or "404") => ChatError.ModelNotFound,
        (413, _) or (_, "context_length_exceeded") => ChatError.TooLong,
        (429, _) or (_, "rate_limit_exceeded" or "too_many_requests" or "slow_down" or "429") => ChatError.RateLimited,
        (408 or 504, _) => ChatError.Timeout,
        ( >= 500, _) or (_, "server_error" or "service_unavailable" or "api_error") => ChatError.Overloaded,
        (_, "safety" or "recitation" or "prohibited_content" or "spii" or "blocklist" or "content_blocked" or "language") => ChatError.Refused,
        _ => ChatError.Unknown,
    };

    protected static string Value(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "", JsonValueKind.Number => value.GetRawText(), _ => "",
        } : "";

    protected static HttpRequestMessage Post(string url, JsonObject body) =>
        new(HttpMethod.Post, url) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
}

/// <summary>OpenAI dan OpenRouter memakai format Responses API yang sama.</summary>
public sealed class ResponsesBackend(HttpClient http, string address, bool isOpenAi) : HttpBackend(http)
{
    // Daftar OpenAI hanya berisi nama, jadi model suara, gambar, dan sejenisnya disaring dari namanya.
    private static readonly string[] NotChat = ["audio", "image", "realtime", "transcribe", "tts", "live", "search", "cyber", "instruct"];

    protected override HttpRequestMessage Question(ChatRequest r)
    {
        var body = new JsonObject
        {
            ["model"] = r.Model, ["instructions"] = r.System, ["stream"] = true,
            ["input"] = new JsonArray([.. r.Turns.Select(t => new JsonObject { ["role"] = t.FromUser ? "user" : "assistant", ["content"] = t.Text })]),
        };
        if (isOpenAi) body["store"] = false; // percakapan tidak ditinggal di server
        return Signed(Post(address + "/responses", body), r.Key);
    }

    protected override HttpRequestMessage ModelList(string key) => Signed(new(HttpMethod.Get, address + "/models"), key);
    protected override HttpRequestMessage? KeyCheck(string key) => isOpenAi ? null : Signed(new(HttpMethod.Get, address + "/key"), key);

    protected override string? Text(JsonElement data)
    {
        switch (Value(data, "type"))
        {
            case "response.output_text.delta": return Value(data, "delta");
            case "response.refusal.delta": throw new ChatException(ChatError.Refused);
            case "response.failed" when data.TryGetProperty("response", out var failed): throw Stopped(failed);
            case "response.incomplete": throw new ChatException(ChatError.CutOff);
            case "error": throw Stopped(data);
            default: return null;
        }

        static ChatException Stopped(JsonElement source)
        {
            var (code, message) = Error(source);
            return new(Classify(0, code), message);
        }
    }

    protected override IEnumerable<ChatModel> Models(JsonElement root)
    {
        if (!root.TryGetProperty("data", out var list) || list.ValueKind != JsonValueKind.Array) yield break;
        var models = list.EnumerateArray().Select(m => (Id: Value(m, "id"), Name: Value(m, "name"), Created: Value(m, "created"), Item: m));
        foreach (var m in models.OrderByDescending(m => m.Created.PadLeft(12, '0')))
        {
            if (isOpenAi ? !IsOpenAiChat(m.Id) : !IsRouterChat(m.Id, m.Item)) continue;
            yield return new(m.Id, m.Name.Length > 0 ? m.Name : m.Id);
        }
    }

    private static bool IsOpenAiChat(string id) => !NotChat.Any(x => id.Contains(x, StringComparison.OrdinalIgnoreCase))
        && (id.StartsWith("gpt-", StringComparison.Ordinal) || id.StartsWith("chat", StringComparison.Ordinal) || (id.Length > 1 && id[0] == 'o' && char.IsDigit(id[1])));

    private static bool IsRouterChat(string id, JsonElement model)
    {
        if (id.Length == 0 || id.Contains(':') && !id.EndsWith(":free", StringComparison.Ordinal)) return false; // varian batch dan sejenisnya
        return id.StartsWith("openrouter/auto", StringComparison.Ordinal)
            || model.TryGetProperty("architecture", out var a) && a.TryGetProperty("output_modalities", out var output)
            && output.ValueKind == JsonValueKind.Array && output.EnumerateArray().All(o => o.GetString() == "text");
    }

    private static HttpRequestMessage Signed(HttpRequestMessage message, string key)
    {
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return message;
    }
}

public sealed class GeminiBackend(HttpClient http, string address = "https://generativelanguage.googleapis.com/v1beta") : HttpBackend(http)
{
    private static readonly string[] NotChat = ["live", "tts", "image", "banana", "embedding", "robotics", "computer", "omni", "translate", "audio"];

    protected override HttpRequestMessage Question(ChatRequest r) => Signed(Post(address + "/interactions?alt=sse", new JsonObject
    {
        ["model"] = r.Model, ["system_instruction"] = r.System, ["stream"] = true, ["store"] = false, // percakapan tidak ditinggal di server
        ["input"] = new JsonArray([.. r.Turns.Select(t => new JsonObject
        {
            ["type"] = t.FromUser ? "user_input" : "model_output",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = t.Text }),
        })]),
    }), r.Key);

    protected override HttpRequestMessage ModelList(string key) => Signed(new(HttpMethod.Get, address + "/models?pageSize=200"), key);

    protected override string? Text(JsonElement data)
    {
        switch (Value(data, "event_type"))
        {
            case "step.delta": return data.TryGetProperty("delta", out var delta) && Value(delta, "type") == "text" ? Value(delta, "text") : null;
            case "error":
                var (code, message) = Error(data);
                throw new ChatException(Classify(0, code), message);
            default: return null;
        }
    }

    protected override IEnumerable<ChatModel> Models(JsonElement root)
    {
        if (!root.TryGetProperty("models", out var list) || list.ValueKind != JsonValueKind.Array) yield break;
        foreach (var m in list.EnumerateArray())
        {
            string id = Value(m, "name").Replace("models/", "");
            if (!id.StartsWith("gemini", StringComparison.Ordinal) || NotChat.Any(x => id.Contains(x, StringComparison.Ordinal))) continue;
            yield return new(id, Value(m, "displayName") is { Length: > 0 } name ? name : id);
        }
    }

    // Kunci di header, bukan di alamat, supaya tidak pernah ikut tercatat bersama URL.
    private static HttpRequestMessage Signed(HttpRequestMessage message, string key)
    {
        message.Headers.TryAddWithoutValidation("x-goog-api-key", key);
        message.Headers.TryAddWithoutValidation("Api-Revision", "2026-05-20");
        return message;
    }
}
