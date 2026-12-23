using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Lekuk.Windows;

/// <summary>Taskbar Windows: dibaca, disembunyikan, dan ditampilkan lagi.</summary>
public static class Taskbar
{
    /// <summary>Taskbar layar utama lebih dulu, lalu layar lain. Kosong bila Explorer sedang dimulai ulang.</summary>
    public static List<nint> Windows()
    {
        var found = new List<nint>();
        foreach (string type in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (nint hwnd = FindWindowEx(0, 0, type, null); hwnd != 0; hwnd = FindWindowEx(0, hwnd, type, null)) found.Add(hwnd);
        return found;
    }

    public static bool IsVisible => Windows().Any(IsWindowVisible);

    /// <summary>Pilihan "sembunyikan taskbar secara otomatis" di Windows.</summary>
    public static bool AutoHide
    {
        get { var data = Data(); return ((int)SHAppBarMessage(4, ref data) & 1) != 0; }
        set { var data = Data(); data.Param = value ? 1 : 2; SHAppBarMessage(10, ref data); }
    }

    public static void Show(bool visible)
    {
        // Tidak menunggu: Explorer yang sedang sibuk tidak boleh ikut menghentikan Lekuk.
        foreach (nint hwnd in Windows()) ShowWindowAsync(hwnd, visible ? 8 : 0);
    }

    internal static uint ExplorerProcess()
    {
        uint process = 0;
        if (Windows() is [var first, ..]) GetWindowThreadProcessId(first, out process);
        return process;
    }

    private static APPBARDATA Data() => new() { Size = Marshal.SizeOf<APPBARDATA>(), Window = Windows().FirstOrDefault() };

    [StructLayout(LayoutKind.Sequential)] private struct APPBARDATA { public int Size; public nint Window; public uint Message, Edge; public int Left, Top, Right, Bottom; public nint Param; }
    [DllImport("shell32.dll")] private static extern nint SHAppBarMessage(uint message, ref APPBARDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string? type, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
}

/// <summary>
/// Keadaan asli taskbar, ditulis ke disk sebelum diubah. Selama catatan ini ada, taskbar sedang disembunyikan oleh Lekuk.
/// </summary>
public sealed class TaskbarRecord(string folder)
{
    private const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    private readonly string _file = Path.Combine(folder, "taskbar-asli.txt");

    // Tanda seru: Windows baru menghapus perintahnya setelah selesai dijalankan.
    private string Name => "!Lekuk.Taskbar." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)))[..8];

    public bool Exists => File.Exists(_file);

    /// <param name="recovery">Perintah pemulihan yang dijalankan Windows saat masuk berikutnya, untuk keadaan seperti listrik padam.</param>
    public void Save(bool autoHide, string recovery)
    {
        Directory.CreateDirectory(folder);
        using (var stream = new FileStream(_file, FileMode.Create))
        {
            stream.WriteByte((byte)(autoHide ? '1' : '0'));
            stream.Flush(true); // sampai ke disk, bukan hanya ke memori
        }
        using var key = Registry.CurrentUser.CreateSubKey(RunOnce);
        key.SetValue(Name, recovery);
    }

    /// <summary>Mengembalikan taskbar seperti semula. Aman dipanggil berulang.</summary>
    public void Restore()
    {
        bool autoHide;
        try { autoHide = File.ReadAllText(_file).StartsWith('1'); }
        catch (FileNotFoundException) { return; }
        catch (IOException) { autoHide = false; }
        for (int i = 0; i < 40 && Taskbar.Windows().Count == 0; i++) Thread.Sleep(500); // Explorer belum siap
        Taskbar.AutoHide = autoHide;
        Taskbar.Show(true);
        // Explorer bisa memproses perintah pertama terlambat.
        for (int i = 0; i < 20 && (!Taskbar.IsVisible || Taskbar.AutoHide != autoHide); i++) { Thread.Sleep(100); Taskbar.AutoHide = autoHide; Taskbar.Show(true); }
        Delete();
    }

    private void Delete()
    {
        try { File.Delete(_file); } catch (IOException) { }
        using var key = Registry.CurrentUser.OpenSubKey(RunOnce, true);
        key?.DeleteValue(Name, false);
    }
}

/// <summary>
/// Menyembunyikan taskbar selama Lekuk berjalan. Yang memulihkannya ada tiga lapis: Lekuk sendiri saat berhenti, proses penjaga bila
/// Lekuk jatuh atau dihentikan paksa, dan RunOnce bila komputer mati mendadak.
/// </summary>
public sealed class TaskbarHider(string folder) : IDisposable
{
    public const string WatchMode = "--jaga-taskbar", RecoverMode = "--pulihkan-taskbar";

    private readonly TaskbarRecord _record = new(folder);
    private readonly Lock _lock = new();
    private WinEventProc? _callback;
    private nint _hook;
    private uint _explorer;
    private Process? _keeper;

    public bool IsHidden { get; private set; }

    /// <returns>Null bila berhasil, atau alasannya.</returns>
    public Task<string?> HideAsync() => Task.Run(() =>
    {
        lock (_lock)
        {
            if (IsHidden) return null;
            try
            {
                // Catatan lama berarti pemulihan sebelumnya belum sempat berjalan; keadaan aslinya jangan ditimpa.
                if (!_record.Exists) _record.Save(Taskbar.AutoHide, $"\"{Environment.ProcessPath}\" {RecoverMode} \"{folder}\"");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return T("Keadaan asli taskbar tidak bisa dicatat, jadi taskbar tidak disembunyikan."); }
            if (!StartKeeper())
            {
                _record.Restore();
                return T("Penjaga taskbar tidak bisa dijalankan, jadi taskbar tidak disembunyikan.");
            }
            IsHidden = true;
            Press();
            return null;
        }
    });

    public Task ShowAsync() => Task.Run(Show);

    private void Show()
    {
        lock (_lock)
        {
            // Juga memulihkan sisa dari proses sebelumnya yang tidak sempat dibereskan.
            if (!IsHidden) { _record.Restore(); return; }
            IsHidden = false;
            _record.Restore();
            // Penjaganya dihentikan setelah taskbar pulih, bukan sebelumnya.
            try { _keeper?.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            _keeper?.Dispose();
            _keeper = null;
        }
    }

    private static void Press()
    {
        Taskbar.Show(false);
        Taskbar.AutoHide = true; // tanpa ini tempatnya tetap kosong
        Taskbar.Show(false);
    }

    /// <summary>
    /// Panggil tiap detik dari thread tampilan; pengawas jendelanya memakai antrean pesan thread itu.
    /// Explorer memunculkan taskbar lagi pada keadaan tertentu, misalnya setelah dimulai ulang.
    /// </summary>
    public void Keep()
    {
        if (!IsHidden) { Unhook(); return; }
        uint explorer = Taskbar.ExplorerProcess();
        if (explorer != 0 && explorer != _explorer)
        {
            bool restarted = _explorer != 0;
            Unhook();
            _explorer = explorer;
            _callback = (_, _, hwnd, obj, _, _, _) => { if (obj == 0 && IsHidden && Taskbar.Windows().Contains(hwnd)) Taskbar.Show(false); };
            _hook = SetWinEventHook(0x8002, 0x8002, 0, _callback, explorer, 0, 0); // EVENT_OBJECT_SHOW
            if (restarted) Task.Run(() => { lock (_lock) if (IsHidden) Press(); });
        }
        else if (Taskbar.IsVisible) Taskbar.Show(false);
    }

    private void Unhook()
    {
        if (_hook != 0) UnhookWinEvent(_hook);
        (_hook, _explorer, _callback) = (0, 0, null);
    }

    private bool StartKeeper()
    {
        try
        {
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, ReadyName(Environment.ProcessId));
            ready.Reset();
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
            foreach (string arg in new[] { WatchMode, Environment.ProcessId.ToString(), folder }) start.ArgumentList.Add(arg);
            _keeper = Process.Start(start);
            if (_keeper is null || !ready.WaitOne(TimeSpan.FromSeconds(8))) return false;
            _keeper.Exited += (_, _) =>
            {
                // Penjaganya dihentikan orang: ganti, atau kembalikan taskbar.
                lock (_lock) if (IsHidden && !StartKeeper()) Show();
            };
            _keeper.EnableRaisingEvents = true;
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Isi proses penjaga: menunggu Lekuk berhenti, lalu memulihkan taskbar bila belum pulih.</summary>
    public static int Watch(int process, string folder)
    {
        try
        {
            using var main = Process.GetProcessById(process);
            if (EventWaitHandle.TryOpenExisting(ReadyName(process), out var ready)) { ready.Set(); ready.Dispose(); }
            main.WaitForExit();
        }
        catch (ArgumentException) { } // sudah berhenti
        new TaskbarRecord(folder).Restore();
        return 0;
    }

    /// <summary>Pemulihan setelah komputer mati mendadak. Bila Lekuk ikut berjalan lagi, urusannya diserahkan ke sana.</summary>
    public static int Recover(string folder, string instance)
    {
        for (int i = 0; i < 40; i++)
        {
            if (Mutex.TryOpenExisting(instance, out var running)) { running.Dispose(); return 0; }
            if (i >= 20 && Taskbar.Windows().Count > 0) break;
            Thread.Sleep(1000);
        }
        new TaskbarRecord(folder).Restore();
        return 0;
    }

    public void Dispose()
    {
        Unhook();
        Show();
    }

    private static string ReadyName(int process) => $@"Local\Lekuk.Penjaga.{process}";

    private delegate void WinEventProc(nint hook, uint ev, nint hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
}
