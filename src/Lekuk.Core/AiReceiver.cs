using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lekuk.Core;

/// <summary>Menerima event hook hanya dari komputer ini dan hanya dengan token yang benar.</summary>
public sealed class AiReceiver(string token, Action<AiEvent> onEvent, int port = ClaudeHooks.Port) : IDisposable
{
    private const long MaxBody = 32 * 1024 * 1024;
    private readonly byte[] _expected = Encoding.UTF8.GetBytes("Bearer " + token);
    private readonly HttpListener _listener = new();

    /// <returns>False bila port sudah dipakai aplikasi lain.</returns>
    public bool TryStart()
    {
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/lekuk/");
        try { _listener.Start(); }
        catch (HttpListenerException) { return false; }
        _ = Task.Run(LoopAsync);
        return true;
    }

    private async Task LoopAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            _ = HandleAsync(context);
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            context.Response.StatusCode = await ReadAsync(context.Request);
            context.Response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    // Balasan selalu tanpa isi, jadi Lekuk tidak pernah memengaruhi keputusan Claude Code.
    private async Task<int> ReadAsync(HttpListenerRequest request)
    {
        byte[] given = Encoding.UTF8.GetBytes(request.Headers["Authorization"] ?? "");
        if (!CryptographicOperations.FixedTimeEquals(given, _expected)) return 403;
        if (request.HttpMethod != "POST" || request.Url?.AbsolutePath != ClaudeHooks.Path) return 404;
        if (request.ContentLength64 is < 0 or > MaxBody) return 413;
        try
        {
            using var json = await JsonDocument.ParseAsync(request.InputStream);
            if (AiEvent.Parse(json.RootElement) is not { } e) return 400;
            onEvent(e);
            return 200;
        }
        catch (JsonException) { return 400; }
    }

    public void Dispose() => _listener.Close();
}
