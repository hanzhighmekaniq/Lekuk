using System.IO;
using System.Security.Cryptography;
using System.Windows.Threading;
using Lekuk.Core;

namespace Lekuk.App;

public enum AiConnection { NotConnected, Connected, PortBusy }

/// <summary>Menghubungkan penerima hook, status sesi, dan pemasangan di Claude Code.</summary>
public sealed class AiMonitor : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly string _headerFile;
    private AiReceiver? _receiver;
    private bool _portBusy, _installed;

    public AiMonitor(string dataFolder)
    {
        _headerFile = Path.Combine(dataFolder, "hook-token.txt");
        CheckInstalled();
    }

    public AiSessions Sessions { get; } = new();
    public AiConnection Connection => !_installed ? AiConnection.NotConnected
        : _portBusy ? AiConnection.PortBusy : AiConnection.Connected;

    public static string SettingsFile => Path.Combine(
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } custom
            ? custom : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
        "settings.json");

    /// <summary>Status sebuah sesi berubah.</summary>
    public event Action<AiSession>? StateChanged;
    public event Action? ConnectionChanged;

    public void Start()
    {
        _receiver = new AiReceiver(Token(), e => _dispatcher.BeginInvoke(() => Apply(e)));
        _portBusy = !_receiver.TryStart();
        ConnectionChanged?.Invoke();
    }

    public void Apply(AiEvent e)
    {
        var now = DateTimeOffset.Now;
        Sessions.Forget(now);
        if (Sessions.Apply(e, now) is { } changed) StateChanged?.Invoke(changed);
    }

    /// <returns>Lokasi cadangan, atau null bila sebelumnya belum ada file.</returns>
    public string? Connect() => Rewrite(json => ClaudeHooks.Install(json,
        Path.Combine(Environment.SystemDirectory, "curl.exe"), _headerFile));

    public string? Disconnect() => Rewrite(ClaudeHooks.Remove);

    private string? Rewrite(Func<string?, string> change)
    {
        // Bila settings.json berupa tautan, yang diubah adalah file aslinya.
        string path = SettingsFile;
        if (File.Exists(path)) path = File.ResolveLinkTarget(path, true)?.FullName ?? path;

        string? original = File.Exists(path) ? File.ReadAllText(path) : null;
        string updated = change(original);
        string? backup = null;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".lekuk.tmp";
        File.WriteAllText(temp, updated);
        if (original is null) File.Move(temp, path);
        else
        {
            backup = $"{path}.lekuk-{DateTime.Now:yyyyMMdd-HHmmss}.bak";
            File.Replace(temp, path, backup);
        }
        CheckInstalled();
        ConnectionChanged?.Invoke();
        return backup;
    }

    private void CheckInstalled()
    {
        try { _installed = File.Exists(SettingsFile) && ClaudeHooks.IsInstalled(File.ReadAllText(SettingsFile)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _installed = false; }
    }

    private string Token()
    {
        const string prefix = "Authorization: Bearer ";
        if (File.Exists(_headerFile) && File.ReadAllText(_headerFile).Trim() is var line
            && line.StartsWith(prefix) && line.Length >= prefix.Length + 32) return line[prefix.Length..];
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Directory.CreateDirectory(Path.GetDirectoryName(_headerFile)!);
        File.WriteAllText(_headerFile, prefix + token);
        return token;
    }

    public void Dispose() => _receiver?.Dispose();
}
