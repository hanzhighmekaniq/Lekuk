using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Lekuk.Windows;

/// <summary>Membuka berkas dengan aplikasi Microsoft Store tertentu, yang tidak punya berkas program untuk dijalankan langsung.</summary>
public static class StoreApps
{
    private static readonly Guid DataObject = new("0000010e-0000-0000-C000-000000000046"), DataHandler = new("B8C0BD9F-ED24-455c-83E6-D5390C4FE8C4");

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
                Guid item = typeof(IShellItem).GUID, array = new("b63ea76d-1f85-456f-a19c-48159efa858b");
                if (SHCreateItemFromParsingName(file, 0, in item, out var one) != 0) { all = false; continue; }
                nint list = 0;
                try { all &= SHCreateShellItemArrayFromShellItem(one, in array, out list) == 0 && manager.ActivateForFile(id, list, null, out _) >= 0 || OpenWith(id, file, one); }
                finally { if (list != 0) Marshal.Release(list); Marshal.ReleaseComObject(one); }
            }
            return all;
        }
        finally { Marshal.ReleaseComObject(manager); }
    }

    /// <summary>Lewat daftar "Buka dengan" milik Windows, untuk aplikasi desktop yang dikemas di Store seperti Paint.</summary>
    private static bool OpenWith(string id, string file, IShellItem item)
    {
        if (SHAssocEnumHandlers(Path.GetExtension(file) is { Length: > 0 } extension ? extension : ".", 0, out var handlers) != 0) return false;
        try
        {
            while (handlers.Next(1, out var handler, out uint got) == 0 && got == 1)
                try
                {
                    if (handler.GetName(out string? name) != 0 || name is null || !IsFrom(id, name)) continue;
                    if (item.BindToHandler(0, in DataHandler, in DataObject, out object? data) != 0 || data is not IDataObject files) return false;
                    return handler.Invoke(files) >= 0;
                }
                finally { Marshal.ReleaseComObject(handler); }
            return false;
        }
        finally { Marshal.ReleaseComObject(handlers); }
    }

    /// <summary>Penangannya bernama sama dengan aplikasinya, atau programnya ada di folder paket aplikasi itu: "Microsoft.Paint_11.0.0.0_x64__8wekyb3d8bbwe".</summary>
    private static bool IsFrom(string id, string handler)
    {
        if (handler.Equals(id, StringComparison.OrdinalIgnoreCase)) return true;
        string family = id.Split('!')[0];
        int cut = family.LastIndexOf('_');
        return cut > 0 && handler.Split('\\').Any(folder => folder.StartsWith(family[..cut] + "_", StringComparison.OrdinalIgnoreCase) && folder.EndsWith(family[cut..], StringComparison.OrdinalIgnoreCase));
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] private class ApplicationActivationManager;

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string? arguments, int options, out uint process);
        [PreserveSig] int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string id, nint items, [MarshalAs(UnmanagedType.LPWStr)] string? verb, out uint process);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? result);
    }

    [ComImport, Guid("973810ae-9599-4b88-9e4d-6ee98c9552da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumAssocHandlers
    {
        [PreserveSig] int Next(uint count, [MarshalAs(UnmanagedType.Interface)] out IAssocHandler handler, out uint got);
    }

    [ComImport, Guid("F04061AC-1659-4a3f-A954-775AA57FC083"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAssocHandler
    {
        [PreserveSig] int GetName([MarshalAs(UnmanagedType.LPWStr)] out string? name);
        [PreserveSig] int GetUIName([MarshalAs(UnmanagedType.LPWStr)] out string? name);
        [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] out string? path, out int index);
        [PreserveSig] int IsRecommended();
        [PreserveSig] int MakeDefault([MarshalAs(UnmanagedType.LPWStr)] string description);
        [PreserveSig] int Invoke(IDataObject data);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out IShellItem item);
    [DllImport("shell32.dll")] private static extern int SHCreateShellItemArrayFromShellItem(IShellItem item, in Guid iid, out nint array);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHAssocEnumHandlers(string extension, int filter, out IEnumAssocHandlers handlers);
}
