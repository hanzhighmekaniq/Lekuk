using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Lekuk.Windows;

/// <summary>Tempat Sampah, folder Unduhan, dan tombol tampilkan desktop.</summary>
public static class ShellPlaces
{
    public const string RecycleBin = "shell:RecycleBinFolder";

    public static string Downloads
    {
        get
        {
            if (SHGetKnownFolderPath(new("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out nint text) != 0) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            try { return Marshal.PtrToStringUni(text)!; }
            finally { Marshal.FreeCoTaskMem(text); }
        }
    }

    /// <summary>Cukup mencari satu berkas. SHQueryRecycleBin menjumlahkan ukuran semuanya, dan itu terasa bila isinya banyak karena keadaannya diperiksa terus.</summary>
    public static bool IsRecycleBinEmpty()
    {
        using var user = WindowsIdentity.GetCurrent();
        return !DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable).Any(d =>
        {
            try { return Directory.EnumerateFiles(Path.Combine(d.Name, "$Recycle.Bin", user.User!.Value), "$I*").Any(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; } // drive tanpa Tempat Sampah atau tanpa kartu
        });
    }

    /// <summary>Windows menanyakan dulu sebelum benar-benar menghapus.</summary>
    public static void EmptyRecycleBin(nint owner) => SHEmptyRecycleBin(owner, null, 0);

    /// <summary>Memindahkan ke Tempat Sampah, jadi masih bisa dipulihkan.</summary>
    public static void Recycle(IEnumerable<string> paths)
    {
        var work = new SHFILEOPSTRUCT { Function = 3, From = string.Join('\0', paths) + "\0\0", Flags = 0x40 };
        SHFileOperation(ref work);
    }

    /// <summary>Menekan Win+D: menurunkan semua jendela, atau mengembalikannya. Perintah yang sama lewat Shell.Application tidak berefek di Windows 11 terbaru.</summary>
    public static void ToggleDesktop() => InputSender.Press(0x5B, 0x44);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT { public nint Window; public uint Function; public string From; public string? To; public ushort Flags; public bool Aborted; public nint Mappings; public string? Title; }
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(nint owner, string? root, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref SHFILEOPSTRUCT work);
}
