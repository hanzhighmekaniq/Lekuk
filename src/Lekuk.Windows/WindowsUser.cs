using System.Diagnostics;
using Windows.Storage.Streams;
using Windows.System;

namespace Lekuk.Windows;

/// <summary>Nama dan foto akun Windows, serta susunan Menu Mulai bawaannya. Semuanya hanya dibaca di komputer ini.</summary>
public static class WindowsUser
{
    /// <summary>Kode negara dari pengaturan Windows, misalnya "ID". Format tanggalnya bisa saja memakai negara lain.</summary>
    public static string Country() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\International\Geo", "Name", null) is string { Length: 2 } name ? name.ToUpperInvariant()
        : System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName;

    public static async Task<(string Name, byte[]? Picture)> ReadAsync()
    {
        try
        {
            if ((await User.FindAllAsync(UserType.LocalUser, UserAuthenticationStatus.LocallyAuthenticated)).FirstOrDefault() is not { } user) return (Environment.UserName, null);
            string name = await user.GetPropertyAsync(KnownUserProperties.DisplayName) as string is { Length: > 0 } text ? text : Environment.UserName;
            if (await user.GetPictureAsync(UserPictureSize.Size64x64) is not { } file) return (name, null);
            using var stream = await file.OpenReadAsync();
            var bytes = new byte[stream.Size];
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
            return (name, bytes);
        }
        catch (Exception) { return (Environment.UserName, null); } // API akun bisa ditolak kebijakan perusahaan
    }

    /// <summary>Aplikasi yang disematkan di Menu Mulai Windows, lewat perintah resmi Export-StartLayout.</summary>
    /// <returns>Kosong bila Windows menolak.</returns>
    public static async Task<string> StartLayoutAsync(string folder)
    {
        string file = Path.Combine(folder, "menu-mulai.json");
        try
        {
            using var process = Process.Start(new ProcessStartInfo("powershell.exe") { CreateNoWindow = true, ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", $"Export-StartLayout -Path '{file.Replace("'", "''")}'" } });
            if (process is null) return "";
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(limit.Token);
            return File.Exists(file) ? await File.ReadAllTextAsync(file, limit.Token) : "";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or OperationCanceledException) { return ""; }
        finally { try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }
}
