using System.Net.Http;
using System.Text;
using Lekuk.Core;
using Lekuk.Core.Chat;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Tanya AI: satu percakapan yang hanya ada di memori, memakai API key milik pengguna.</summary>
public sealed class ChatService : IDisposable
{
    private static readonly TimeSpan Silence = TimeSpan.FromMinutes(3), Frame = TimeSpan.FromMilliseconds(50);

    private readonly SettingsService _settings;
    private readonly Secrets _secrets;
    private readonly AlertService _alerts;
    private readonly HttpClient _http;
    private readonly Dictionary<ChatProvider, IChatBackend> _backends;
    private readonly Dictionary<ChatProvider, IReadOnlyList<ChatModel>> _models = [];
    private readonly Dictionary<ChatProvider, bool> _hasKey = [];
    private CancellationTokenSource? _running;

    /// <param name="testServer">Alamat server tiruan untuk pengujian; null berarti alamat resmi tiap penyedia.</param>
    public ChatService(SettingsService settings, Secrets secrets, AlertService alerts, string? testServer)
    {
        (_settings, _secrets, _alerts) = (settings, secrets, alerts);
        // Jawaban panjang bisa mengalir bermenit-menit, jadi batas waktunya diatur sendiri di bawah.
        _http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15), PooledConnectionLifetime = TimeSpan.FromMinutes(10) }) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("desktop-notch/1.0");
        _backends = new()
        {
            [ChatProvider.Claude] = new ClaudeBackend(_http, testServer),
            [ChatProvider.OpenAi] = new ResponsesBackend(_http, testServer is null ? "https://api.openai.com/v1" : testServer + "/openai", true),
            [ChatProvider.Gemini] = testServer is null ? new GeminiBackend(_http) : new GeminiBackend(_http, testServer + "/gemini"),
            [ChatProvider.OpenRouter] = new ResponsesBackend(_http, testServer is null ? "https://openrouter.ai/api/v1" : testServer + "/openrouter", false),
        };
    }

    public Conversation Talk { get; } = new();
    /// <summary>Halamannya sedang dilihat, jadi jawaban tidak perlu diumumkan.</summary>
    public bool IsWatched { get; set; }
    public Action OpenPage { get; set; } = () => { };
    public event Action? Changed;
    /// <summary>Jawaban terakhir bertambah panjang.</summary>
    public event Action? Grew;

    public ProviderInfo Provider => ProviderInfo.Get(_settings.Current.ChatProvider);
    public ChatModel Model => _settings.Current.ChatModels.FirstOrDefault(m => m.Provider == Provider.Id) is { } pick ? new(pick.Id, pick.Name) : Provider.DefaultModel;
    public bool IsReady => HasKey(Provider.Id);

    public bool HasKey(ChatProvider id)
    {
        if (!_hasKey.TryGetValue(id, out bool has)) _hasKey[id] = has = _secrets.Read(Name(id)) is not null;
        return has;
    }

    public void Use(ChatProvider id)
    {
        _settings.Update(s => s.ChatProvider = id);
        Changed?.Invoke();
    }

    public void Use(ChatModel model)
    {
        var id = Provider.Id;
        _settings.Update(s => s.ChatModels = [.. s.ChatModels.Where(m => m.Provider != id), new(id, model.Id, model.Name)]);
        Changed?.Invoke();
    }

    /// <summary>Memeriksa kunci ke penyedianya lalu menyimpannya.</summary>
    /// <returns>Null bila berfungsi. Kunci yang ditolak tidak disimpan; masalah lain, misalnya tanpa internet, tetap disimpan.</returns>
    public async Task<string?> SaveKeyAsync(ChatProvider id, string key)
    {
        key = key.Trim();
        string name = ProviderInfo.Get(id).Name;
        if (key.Length < 8 || !key.All(c => c is > ' ' and < '\x7f')) return T("Kunci ini tampaknya tidak lengkap.");
        string? problem = null;
        try { _models[id] = await ListAsync(id, key); }
        catch (ChatException ex)
        {
            problem = ChatText.Explain(ex.Error, name, "");
            if (ex.Error == ChatError.BadKey) return problem;
            problem = T("Tersimpan, tetapi belum bisa dipastikan berfungsi.") + " " + problem;
        }
        if (!_secrets.Write(Name(id), key)) return T("Windows menolak menyimpan kunci ini.");
        _hasKey[id] = true;
        Changed?.Invoke();
        return problem;
    }

    public void RemoveKey(ChatProvider id)
    {
        if (id == Provider.Id) Stop();
        _secrets.Delete(Name(id));
        _hasKey[id] = false;
        _models.Remove(id);
        Changed?.Invoke();
    }

    /// <exception cref="ChatException" />
    public async Task<IReadOnlyList<ChatModel>> ModelsAsync(ChatProvider id)
    {
        if (_models.TryGetValue(id, out var known)) return known;
        if (_secrets.Read(Name(id)) is not { } key) return [];
        return _models[id] = await ListAsync(id, key);
    }

    public void Ask(string question)
    {
        if (string.IsNullOrWhiteSpace(question) || Talk.IsBusy || !IsReady) return;
        Talk.Ask(question, Model.Name);
        _ = AnswerAsync();
    }

    public void Retry()
    {
        if (IsReady && Talk.Retry(Model.Name) is not null) _ = AnswerAsync();
    }

    public void Stop()
    {
        if (!Talk.IsBusy) return;
        Talk.Stop();
        _running?.Cancel();
        Changed?.Invoke();
    }

    public void Clear()
    {
        Stop();
        Talk.Clear();
        Changed?.Invoke();
    }

    /// <summary>Data contoh untuk memeriksa tampilan; tanpa kunci maupun jaringan.</summary>
    public void Set(ChatProvider[] keys, IReadOnlyList<ChatModel> models)
    {
        foreach (var id in Enum.GetValues<ChatProvider>()) _hasKey[id] = keys.Contains(id);
        _models[Provider.Id] = models;
        Changed?.Invoke();
    }

    private async Task AnswerAsync()
    {
        var provider = Provider;
        var model = Model;
        using var running = _running = new CancellationTokenSource();
        Changed?.Invoke();
        if (_secrets.Read(Name(provider.Id)) is not { } key) { Talk.Fail(ChatError.BadKey); Changed?.Invoke(); return; }
        var request = new ChatRequest(key, model.Id, ChatText.System(DateTime.Today, _settings.Current.ChatInstructions), Talk.Turns());
        try
        {
            await StreamAsync(provider.Id, request, text => { Talk.Append(text); Grew?.Invoke(); }, running.Token);
            Talk.Finish();
        }
        catch (OperationCanceledException) when (running.IsCancellationRequested) { return; }
        catch (ChatException ex) { Talk.Fail(ex.Error, ex.Detail.Replace(key, "•••")); }
        catch (OperationCanceledException) { Talk.Fail(ChatError.Timeout); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Talk.Fail(ChatError.Unknown); }
        Changed?.Invoke();
        if (!IsWatched && Talk.Last is { } last) Announce(provider, last);
    }

    /// <exception cref="ChatException" />
    private async Task StreamAsync(ChatProvider id, ChatRequest request, Action<string> grew, CancellationToken cancel)
    {
        var fresh = new StringBuilder();
        var work = Task.Run(async () =>
        {
            using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            silence.CancelAfter(Silence);
            await foreach (string text in _backends[id].AskAsync(request, silence.Token))
            {
                silence.CancelAfter(Silence);
                lock (fresh) fresh.Append(text);
            }
        });
        // Potongannya bisa puluhan per detik; tampilan cukup diperbarui 20 kali per detik.
        while (true)
        {
            bool done = await Task.WhenAny(work, Task.Delay(Frame)) == work;
            cancel.ThrowIfCancellationRequested();
            string text;
            lock (fresh) { text = fresh.ToString(); fresh.Clear(); }
            if (text.Length > 0) grew(text);
            if (done) break;
        }
        await work;
    }

    /// <summary>Satu permintaan di luar percakapan, misalnya terjemahan.</summary>
    /// <param name="show">Menerima seluruh jawabannya sejauh ini, tiap kali bertambah.</param>
    /// <returns>Null bila berhasil, atau penjelasan masalahnya.</returns>
    /// <exception cref="OperationCanceledException" />
    public async Task<string?> CompleteAsync(string system, string text, Action<string> show, CancellationToken cancel)
    {
        var (provider, model) = (Provider, Model);
        if (_secrets.Read(Name(provider.Id)) is not { } key) return ChatText.Explain(ChatError.BadKey, provider.Name, model.Name);
        var answer = new StringBuilder();
        try
        {
            await StreamAsync(provider.Id, new(key, model.Id, system, [new(true, text)]), more => show(answer.Append(more).ToString()), cancel);
            return answer.Length > 0 ? null : ChatText.Explain(ChatError.Unknown, provider.Name, model.Name);
        }
        catch (ChatException ex) { return ChatText.Explain(ex.Error, provider.Name, model.Name); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return ChatText.Explain(ChatError.Timeout, provider.Name, model.Name); }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException)) { return ChatText.Explain(ChatError.Unknown, provider.Name, model.Name); }
    }

    private void Announce(ProviderInfo provider, ChatEntry entry)
    {
        bool failed = entry.State == AnswerState.Failed && entry.Answer.Length == 0;
        string first = string.Concat(Markdown.Parse(entry.Answer).Take(1).SelectMany(b => Markdown.Inline(b.Text)).Select(s => s.Text)).ReplaceLineEndings(" ");
        _alerts.Show(new(failed ? T("{0} gagal menjawab", provider.Name) : T("{0} sudah menjawab", provider.Name),
            failed ? ChatText.Explain(entry.Error, provider.Name, entry.Model) : first, "\uE8F2") { Warn = failed, Logged = false, Clicked = () => OpenPage() });
    }

    private async Task<IReadOnlyList<ChatModel>> ListAsync(ChatProvider id, string key)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { return await Task.Run(() => _backends[id].ModelsAsync(key, limit.Token)); }
        catch (OperationCanceledException) { throw new ChatException(ChatError.Timeout); }
    }

    private static string Name(ChatProvider id) => "ai/" + id;

    public void Dispose()
    {
        _running?.Cancel();
        _http.Dispose();
    }
}
