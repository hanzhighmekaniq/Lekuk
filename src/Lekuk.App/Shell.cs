using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Lekuk.App;

public static class Shell
{
    /// <summary>Membuka aplikasi, folder, berkas, atau alamat dengan aplikasi bawaan Windows.</summary>
    public static bool Open(string target, string? arguments = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target, arguments ?? "") { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            MessageBox.Show(T("Tidak bisa membuka {0}.", target) + "\n" + ex.Message, "Lekuk", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }
}
