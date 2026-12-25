using System.Security;
using Microsoft.Win32;

namespace Lekuk.Windows;

/// <summary>Menjalankan aplikasi saat pengguna masuk Windows.</summary>
public static class Startup
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Task Manager mencatat di sini bila pengguna mematikannya dari sana; bit terendah byte pertama berarti mati.
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static bool IsOn(string name, string program)
    {
        using var run = Registry.CurrentUser.OpenSubKey(Run);
        if (run?.GetValue(name) is not string command || !command.Contains(program, StringComparison.OrdinalIgnoreCase)) return false;
        using var approved = Registry.CurrentUser.OpenSubKey(Approved);
        return approved?.GetValue(name) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0;
    }

    /// <summary>Mengarahkan catatan yang masih menunjuk nama program lama; pilihan mati di Task Manager tidak disentuh.</summary>
    public static void Move(string name, string oldProgram, string command)
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(Run, true);
            if (run?.GetValue(name) is string now && now.Contains('\\' + oldProgram, StringComparison.OrdinalIgnoreCase)) run.SetValue(name, command);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException) { }
    }

    /// <returns>Salah bila Windows menolak perubahannya.</returns>
    public static bool Set(string name, string command, bool on)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(Run);
            if (on) run.SetValue(name, command); else run.DeleteValue(name, false);
            // Pilihan terakhir pengguna yang berlaku, jadi catatan lama dari Task Manager dihapus.
            using var approved = Registry.CurrentUser.OpenSubKey(Approved, true);
            approved?.DeleteValue(name, false);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException) { return false; }
    }
}
