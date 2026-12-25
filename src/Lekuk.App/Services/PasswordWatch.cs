using System.Windows.Automation;
using System.Windows.Threading;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Mengetahui bahwa kolom yang sedang dipakai adalah kolom kata sandi, supaya mata di notch terpejam.</summary>
/// <remarks>Yang ditanyakan ke Windows hanya jenis kolomnya. Isinya, nama kolomnya, dan aplikasinya tidak pernah dibaca.</remarks>
public sealed class PasswordWatch : IDisposable
{
    private readonly SettingsService _settings;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly System.Threading.Timer _timer;
    private int _busy;
    private bool _running;

    public PasswordWatch(SettingsService settings)
    {
        _settings = settings;
        _timer = new(_ => Look());
        settings.Changed += Follow;
    }

    public bool IsTyping { get; private set; }
    public event Action? Changed;

    /// <summary>Hanya berjalan selama matanya dipakai.</summary>
    public void Follow()
    {
        bool run = _settings.Current is { IdleEyes: true, EyesShy: true, NotchMinimal: false };
        if (run == _running) return;
        _running = run;
        _timer.Change(run ? 0 : Timeout.Infinite, run ? 350 : Timeout.Infinite);
        if (!run) Set(false);
    }

    /// <summary>Untuk pemeriksa tampilan.</summary>
    internal void Set(bool typing)
    {
        if (IsTyping == typing) return;
        IsTyping = typing;
        Changed?.Invoke();
    }

    private void Look()
    {
        // Aplikasi yang macet membuat jawabannya lama; pertanyaan berikutnya menunggu yang ini selesai.
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            // Tanpa ketikan atau klik baru, kolom yang dipakai tidak mungkin berganti.
            if (IdleTime.Read() > TimeSpan.FromMilliseconds(900)) return;
            bool typing = false;
            try { typing = AutomationElement.FocusedElement?.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty) is true; }
            // Aplikasi lain bisa menjawab dengan galat apa pun; matanya cukup tetap terbuka.
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            _dispatcher.BeginInvoke(() => { if (_running) Set(typing); });
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    public void Dispose() => _timer.Dispose();
}
