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
        foreach (nint hwnd in Windows())
        {
            if (visible) Unfade(hwnd);
            ShowWindowAsync(hwnd, visible ? 8 : 0);
        }
    }

    /// <summary>Membuat taskbar tembus pandang, untuk memunculkannya tanpa terlihat.</summary>
    internal static void Fade(nint hwnd)
    {
        SetWindowLongPtr(hwnd, ExStyle, GetWindowLongPtr(hwnd, ExStyle) | Layered);
        SetLayeredWindowAttributes(hwnd, 0, 0, 2);
    }

    /// <summary>Hanya mengubah taskbar yang dibuat tembus pandang oleh Lekuk, bukan oleh aplikasi penghias taskbar.</summary>
    internal static void Unfade(nint hwnd)
    {
        nint style = GetWindowLongPtr(hwnd, ExStyle);
        if ((style & Layered) == 0 || !GetLayeredWindowAttributes(hwnd, out _, out byte alpha, out uint flags) || (flags & 2) == 0 || alpha != 0) return;
        SetLayeredWindowAttributes(hwnd, 0, 255, 2);
        SetWindowLongPtr(hwnd, ExStyle, style & ~Layered);
    }

    internal static nint StyleOf(nint hwnd) => GetWindowLongPtr(hwnd, ExStyle);
    internal static void SetStyle(nint hwnd, nint style) => SetWindowLongPtr(hwnd, ExStyle, style);
    internal static bool IsShown(nint hwnd) => IsWindowVisible(hwnd);
    internal static void BringForward(nint hwnd) => SetForegroundWindow(hwnd);

    private const int ExStyle = -20;
    private const nint Layered = 0x80000;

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
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(nint hwnd, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
}

/// <summary>
/// Keadaan asli taskbar, ditulis ke disk sebelum diubah. Selama catatan ini ada, taskbar sedang disembunyikan oleh Lekuk.
/// </summary>
public sealed class TaskbarRecord(string folder)
{
    private const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce", TurnName = @"Local\Lekuk.Taskbar.Giliran", OwnerName = @"Local\Lekuk.Taskbar.Pemilik";
    private readonly string _file = Path.Combine(folder, "taskbar-asli.txt");

    // Tanda seru: Windows baru menghapus perintahnya setelah selesai dijalankan.
    private string Prefix => "!Lekuk.Taskbar." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)))[..8];

    /// <summary>Pilihan sembunyi otomatis yang asli; null bila tidak ada catatan.</summary>
    public bool? Read()
    {
        try { return File.ReadAllText(_file).StartsWith('1'); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
        catch (IOException) { return false; }
    }

    public void Save(bool autoHide)
    {
        Directory.CreateDirectory(folder);
        using var stream = new FileStream(_file, FileMode.Create);
        stream.WriteByte((byte)(autoHide ? '1' : '0'));
        stream.Flush(true); // sampai ke disk, bukan hanya ke memori
    }

    /// <summary>Mendaftarkan pemulihan yang dijalankan Windows saat masuk berikutnya, untuk keadaan seperti listrik padam.</summary>
    /// <remarks>Windows menghapus perintah yang sudah dijalankan, jadi tiap kali dipakai nama yang baru.</remarks>
    public void Register(string recovery)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunOnce);
        string name = $"{Prefix}.{Environment.ProcessId}";
        key.SetValue(name, recovery);
        foreach (string old in key.GetValueNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n != name)) key.DeleteValue(old, false);
    }

    /// <summary>Mengembalikan taskbar seperti semula. Aman dipanggil berulang.</summary>
    /// <param name="known">Keadaan asli menurut proses ini, bila catatannya hilang.</param>
    /// <param name="patience">Lama menunggu Explorer yang belum siap.</param>
    /// <returns>Salah bila taskbarnya belum bisa dikembalikan; catatannya tetap disimpan untuk dicoba lagi.</returns>
    public bool Restore(bool? known = null, TimeSpan? patience = null)
    {
        if ((Read() ?? known) is not { } autoHide) return true;
        for (var left = patience ?? TimeSpan.FromSeconds(20); left > TimeSpan.Zero && Taskbar.Windows().Count == 0; left -= TimeSpan.FromSeconds(0.5)) Thread.Sleep(500);
        // Explorer bisa memproses perintah pertama terlambat.
        for (int i = 0; i < 20; i++)
        {
            Taskbar.AutoHide = autoHide;
            Taskbar.Show(true);
            if (Taskbar.IsVisible && Taskbar.AutoHide == autoHide) { Delete(); return true; }
            Thread.Sleep(100);
        }
        return false;
    }

    private void Delete()
    {
        // Terpisah, supaya yang satu tetap dihapus bila yang lain ditolak.
        Try(() => File.Delete(_file));
        Try(() =>
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunOnce, true);
            foreach (string name in key?.GetValueNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)) ?? []) key!.DeleteValue(name, false);
        });

        static void Try(Action step)
        {
            try { step(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
    }

    /// <summary>Menandai proses ini sebagai yang menyembunyikan taskbar. Tandanya hilang sendiri bila prosesnya berhenti.</summary>
    /// <returns>Null bila sudah ada Lekuk lain yang menyembunyikannya.</returns>
    public static EventWaitHandle? Claim()
    {
        var mine = new EventWaitHandle(false, EventResetMode.ManualReset, OwnerName, out bool first);
        if (first) return mine;
        mine.Dispose();
        return null;
    }

    public static bool IsClaimed
    {
        get { bool taken = EventWaitHandle.TryOpenExisting(OwnerName, out var other); other?.Dispose(); return taken; }
    }

    /// <summary>Satu proses pada satu waktu: penjaga lama bisa masih memulihkan saat Lekuk yang baru mulai menyembunyikan.</summary>
    public static T InTurn<T>(Func<T> work)
    {
        using var turn = new Mutex(false, TurnName);
        bool mine;
        try { mine = turn.WaitOne(TimeSpan.FromSeconds(30)); }
        catch (AbandonedMutexException) { mine = true; }
        try { return work(); }
        finally { if (mine) turn.ReleaseMutex(); }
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
    private EventWaitHandle? _claim;
    private bool? _original;
    private volatile bool _reaching;

    public bool IsHidden { get; private set; }

    /// <returns>Null bila berhasil, atau alasannya.</returns>
    public Task<string?> HideAsync() => Task.Run(() =>
    {
        lock (_lock)
        {
            if (IsHidden) return null;
            // Saat baru masuk Windows, Explorer bisa lebih lambat daripada Lekuk.
            for (int i = 0; i < 240 && Taskbar.Windows().Count == 0; i++) Thread.Sleep(500);
            if (Taskbar.Windows().Count == 0) return T("Taskbar Windows tidak ditemukan.");
            if ((_claim = TaskbarRecord.Claim()) is null) return T("Taskbar sudah disembunyikan oleh HanzDeck lain yang sedang berjalan.");
            string? problem = TaskbarRecord.InTurn(Hide);
            if (problem is not null) Unclaim();
            return problem;
        }
    });

    private string? Hide()
    {
        try
        {
            // Catatan lama berarti pemulihan sebelumnya belum sempat berjalan; keadaan aslinya jangan ditimpa.
            _original = _record.Read();
            if (_original is null) _record.Save((_original = Taskbar.AutoHide).Value);
            _record.Register($"\"{Environment.ProcessPath}\" {RecoverMode} \"{(folder.EndsWith('\\') ? folder + '\\' : folder)}\""); // garis miring sebelum tanda kutip harus dobel
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _record.Restore(_original);
            return T("Keadaan asli taskbar tidak bisa dicatat, jadi taskbar tidak disembunyikan.");
        }
        if (!StartKeeper())
        {
            _record.Restore(_original);
            return T("Penjaga taskbar tidak bisa dijalankan, jadi taskbar tidak disembunyikan.");
        }
        IsHidden = true;
        Press();
        return null;
    }

    /// <summary>
    /// Menjalankan sesuatu yang memerlukan isi taskbar. Isinya kosong selama tersembunyi, jadi taskbarnya dimunculkan sebentar
    /// dalam keadaan tembus pandang. Panggil dari luar thread tampilan, langsung setelah pengguna mengeklik.
    /// </summary>
    public bool Reach(Func<bool> work)
    {
        lock (_lock)
        {
            if (!IsHidden || Taskbar.Windows() is not [var main, ..]) return work();
            nint style = Taskbar.StyleOf(main);
            _reaching = true;
            try
            {
                Taskbar.Fade(main);
                ShowQuietly(main);
                for (int i = 0; i < 40 && !Taskbar.IsShown(main); i++) Thread.Sleep(10);
                Taskbar.BringForward(main); // taskbar yang bersembunyi otomatis baru mengisi dirinya saat dipakai
                return work();
            }
            finally
            {
                _reaching = false;
                Taskbar.Show(false);
                // Explorer bisa memunculkannya sekali lagi; warnanya baru dikembalikan setelah benar-benar tersembunyi.
                for (int i = 0, hidden = 0; i < 16 && hidden < 3; i++) { Thread.Sleep(50); hidden = Taskbar.IsShown(main) ? 0 : hidden + 1; }
                Taskbar.Unfade(main);
                Taskbar.SetStyle(main, style);
            }
        }
    }

    public Task ShowAsync() => Task.Run(Show);

    private void Show()
    {
        lock (_lock)
        {
            // Juga memulihkan sisa dari proses sebelumnya yang tidak sempat dibereskan, kecuali Lekuk lain sedang memakainya.
            if (!IsHidden) { if (!TaskbarRecord.IsClaimed) TaskbarRecord.InTurn(() => _record.Restore()); return; }
            IsHidden = false;
            bool restored = TaskbarRecord.InTurn(() => _record.Restore(_original));
            Unclaim();
            // Penjaganya dihentikan setelah taskbar pulih. Bila belum bisa, dialah yang melanjutkannya.
            if (restored) try { _keeper?.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            _keeper?.Dispose();
            _keeper = null;
        }
    }

    private void Unclaim()
    {
        _claim?.Dispose();
        _claim = null;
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
            Unhook();
            _explorer = explorer;
            _callback = (_, _, hwnd, obj, _, _, _) => { if (obj == 0 && IsHidden && !_reaching && Taskbar.Windows().Contains(hwnd)) Taskbar.Show(false); };
            _hook = SetWinEventHook(0x8002, 0x8002, 0, _callback, explorer, 0, 0); // EVENT_OBJECT_SHOW
            Task.Run(() => { lock (_lock) if (IsHidden) Press(); });
        }
        else if (!_reaching && Taskbar.IsVisible) Taskbar.Show(false);
    }

    private static void ShowQuietly(nint hwnd) => ShowWindowAsync(hwnd, 8);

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
            foreach (string arg in new[] { WatchMode, Environment.ProcessId.ToString(), folder, _original == true ? "1" : "0" }) start.ArgumentList.Add(arg);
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
    /// <param name="original">Pilihan sembunyi otomatis yang asli, bila catatannya hilang.</param>
    public static int Watch(int process, string folder, bool? original)
    {
        try
        {
            using var main = Process.GetProcessById(process);
            if (EventWaitHandle.TryOpenExisting(ReadyName(process), out var ready)) { ready.Set(); ready.Dispose(); }
            main.WaitForExit();
        }
        catch (ArgumentException) { } // sudah berhenti
        var record = new TaskbarRecord(folder);
        for (int i = 0; i < 90; i++)
        {
            // Explorer bisa ikut dihentikan, lalu baru dijalankan lagi beberapa menit kemudian.
            for (int wait = 0; wait < 20 && Taskbar.Windows().Count == 0; wait++) Thread.Sleep(1000);
            if (TaskbarRecord.InTurn(() => TaskbarRecord.IsClaimed || record.Restore(original))) break; // Lekuk yang baru sudah mengurusnya, atau sudah pulih
        }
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
        TaskbarRecord.InTurn(() => TaskbarRecord.IsClaimed || new TaskbarRecord(folder).Restore());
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
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd, int command);
}
