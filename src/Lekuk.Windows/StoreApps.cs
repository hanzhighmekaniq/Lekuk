using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Aplikasi Microsoft Store tidak punya berkas program yang bisa diberi alamat berkas, jadi dibuka lewat Windows.</summary>
public static class StoreApps
{
    /// <summary>Panggil dari thread STA.</summary>
    /// <returns>Salah bila aplikasinya tidak menerima berkas seperti ini.</returns>
    public static bool OpenFiles(string id, IEnumerable<string> files)
    {
        var manager = (IApplicationActivationManager)new ApplicationActivationManager();
        try
        {
            bool all = true;
            foreach (string file in files)
            {
                Guid item = new("43826d1e-e718-42ee-bc55-a1e261c37bfe"), array = new("b63ea76d-1f85-456f-a19c-48159efa858b");
                if (SHCreateItemFromParsingName(file, 0, in item, out nint one) != 0) { all = false; continue; }
                nint list = 0;
                try { all &= SHCreateShellItemArrayFromShellItem(one, in array, out list) == 0 && manager.ActivateForFile(id, list, null, out _) >= 0; }
                finally { if (list != 0) Marshal.Release(list); Marshal.Release(one); }
            }
            return all;
        }
        finally { Marshal.ReleaseComObject(manager); }
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] private class ApplicationActivationManager;

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string? arguments, int options, out uint process);
        [PreserveSig] int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string id, nint items, [MarshalAs(UnmanagedType.LPWStr)] string? verb, out uint process);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out nint item);
    [DllImport("shell32.dll")] private static extern int SHCreateShellItemArrayFromShellItem(nint item, in Guid iid, out nint array);
}
