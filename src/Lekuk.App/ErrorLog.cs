using System.IO;
using System.Windows;

namespace Lekuk.App;

/// <summary>Galat yang tidak terduga dicatat di folder data, hanya di komputer ini, supaya satu bagian yang gagal tidak menutup seluruh Lekuk.</summary>
public sealed class ErrorLog(string folder)
{
    private const int Most = 5, Largest = 256 * 1024;
    private static readonly TimeSpan Span = TimeSpan.FromSeconds(10);
    private readonly Queue<DateTime> _recent = [];
    private readonly Lock _lock = new();
    private readonly long _started = Environment.TickCount64;

    /// <returns>Null bila belum pernah ada galat.</returns>
    public static string? FileIn(string folder) => Path.Combine(folder, "galat.txt") is var file && File.Exists(file) ? file : null;

    /// <param name="restart">Dipanggil bila galatnya bertubi-tubi dan tidak akan pulih sendiri, misalnya penggambar layar yang macet.</param>
    public void Watch(Application app, Action restart)
    {
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = Record(e.Exception);
            // Yang gagal sejak dibuka akan gagal lagi, jadi tidak diulang terus.
            if (e.Handled || Environment.TickCount64 - _started < 60_000) return;
            e.Handled = true;
            restart();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Record(ex); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Record(e.Exception); e.SetObserved(); };
    }

    /// <returns>Salah bila sudah terlalu banyak dalam waktu singkat.</returns>
    private bool Record(Exception ex)
    {
        lock (_lock)
        {
            var now = DateTime.Now;
            try
            {
                string file = Path.Combine(folder, "galat.txt");
                if (File.Exists(file) && new FileInfo(file).Length > Largest) File.Delete(file);
                File.AppendAllText(file, $"{now:yyyy-MM-dd HH:mm:ss}  HanzDeck {typeof(ErrorLog).Assembly.GetName().Version?.ToString(3)}\r\n{ex}\r\n\r\n");
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException) { }
            _recent.Enqueue(now);
            while (_recent.Count > 0 && now - _recent.Peek() > Span) _recent.Dequeue();
            return _recent.Count <= Most;
        }
    }
}
