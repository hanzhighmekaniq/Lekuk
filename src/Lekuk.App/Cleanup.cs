using System.Diagnostics;
using System.IO;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Dijalankan saat Lekuk dihapus: menutup yang masih berjalan dan mengembalikan semua yang pernah diubah di luar foldernya sendiri.</summary>
public static class Cleanup
{
    public const string Mode = "--bersihkan", WithData = "--data", QuitSignal = ".Quit";
    /// <summary>Hanya menutup Lekuk yang sedang berjalan, misalnya sebelum diperbarui.</summary>
    public const string QuitMode = "--tutup";

    /// <param name="data">Pengaturan, tugas, catatan, dan API key ikut dihapus.</param>
    public static int Run(string folder, bool data)
    {
        bool clean = Stop(Program.InstanceName(folder == Program.DefaultFolder ? null : folder));
        clean &= TaskbarRecord.InTurn(() => new TaskbarRecord(folder).Restore());
        clean &= Try(() => Startup.Set("Lekuk", "", false), folder == Program.DefaultFolder);
        clean &= Try(() => { var ai = new AiMonitor(folder); if (ai.Connection != AiConnection.NotConnected) ai.Disconnect(); });
        clean &= Try(() => WallpaperService.Undo(folder));
        if (data)
        {
            clean &= Try(() => new Secrets(AppServices.ScopeOf(folder)).DeleteAll());
            clean &= Try(() => DeleteData(folder));
        }
        return clean ? 0 : 1;
    }

    // Folder yang ditunjuk sendiri lewat LEKUK_DATA bisa berisi berkas lain, jadi hanya milik Lekuk yang dihapus di sana.
    private static readonly string[] OwnFiles = ["pengaturan.json*", "data.db*", "hook-token.txt", "pengingat.json*", "rak.json*", "waktu.json*", "cuaca.json*", "naskah.txt", "menu-mulai.json", "galat.txt", "taskbar-asli.txt", "pembaruan.json*", "pasang.log"];
    private static readonly string[] OwnFolders = ["pintasan", "kalender", "lirik", "wallpaper", "pembaruan"];

    private static void DeleteData(string folder)
    {
        if (!Directory.Exists(folder)) return;
        if (folder == Program.DefaultFolder) { Directory.Delete(folder, true); return; }
        foreach (string file in OwnFiles.SelectMany(pattern => Directory.GetFiles(folder, pattern))) File.Delete(file);
        foreach (string own in OwnFolders.Select(name => Path.Combine(folder, name)).Where(Directory.Exists)) Directory.Delete(own, true);
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }

    /// <returns>0 bila Lekuk memang tidak sedang berjalan, 2 bila baru saja ditutup.</returns>
    public static int Quit(string instance)
    {
        if (!IsRunning(instance)) return 0;
        Stop(instance);
        return 2;
    }

    private static bool IsRunning(string instance)
    {
        if (!Mutex.TryOpenExisting(instance, out var running)) return false;
        running.Dispose();
        return true;
    }

    /// <summary>Meminta Lekuk yang sedang berjalan menutup dirinya sendiri, lalu menunggu sampai berkasnya lepas.</summary>
    /// <returns>Salah bila harus dihentikan paksa.</returns>
    private static bool Stop(string instance)
    {
        if (EventWaitHandle.TryOpenExisting(instance + QuitSignal, out var quit)) { quit.Set(); quit.Dispose(); }
        bool answered = Wait(15, () => !IsRunning(instance));
        // Tidak menjawab: dihentikan paksa. Penjaganya mengembalikan taskbar.
        if (!answered) Others(process => Try(process.Kill));
        Wait(5, () => Others(_ => { }) == 0);
        return answered;
    }

    private static bool Wait(double seconds, Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds; Thread.Sleep(100)) if (done()) return true;
        return done();
    }

    /// <summary>Proses lain dari berkas program yang sama.</summary>
    private static int Others(Action<Process> act)
    {
        int count = 0;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath)!))
            using (process)
            {
                string? file = null;
                if (process.Id == Environment.ProcessId || !Try(() => file = process.MainModule?.FileName) || !string.Equals(file, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
                count++;
                act(process);
            }
        return count;
    }

    // Satu langkah yang gagal tidak boleh membatalkan langkah lainnya.
    private static bool Try(Action step, bool needed = true)
    {
        if (!needed) return true;
        try { step(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException) { return false; }
    }
}
