using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <param name="Target">Bisa langsung dijalankan lewat shell, juga untuk aplikasi Microsoft Store.</param>
/// <param name="Path">Berkas program tujuan pintasannya; kosong untuk aplikasi Microsoft Store.</param>
public sealed record InstalledApp(string Name, string Target, string Path = "");

/// <summary>Aplikasi yang sama dengan isi "Semua aplikasi" di Menu Mulai.</summary>
public static class InstalledApps
{
    public const string Folder = @"shell:AppsFolder\";

    public static List<InstalledApp> List()
    {
        var apps = new List<InstalledApp>();
        var folderId = new Guid("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
        var enumItems = new Guid("94f60519-2850-4924-aa5a-d15e84868039");
        var shellItem = typeof(IShellItem).GUID;
        if (SHGetKnownFolderItem(in folderId, 0, 0, in shellItem, out var folder) != 0 || folder is null) return apps;
        var enumId = typeof(IEnumShellItems).GUID;
        if (folder.BindToHandler(0, in enumItems, in enumId, out var found) != 0 || found is not IEnumShellItems items) return apps;
        while (items.Next(1, out var item, out _) == 0 && item is not null)
        {
            if (Name(item, 0) is { Length: > 0 } name && Name(item, 0x80018001) is { Length: > 0 } id) apps.Add(new(name, Folder + id, Link(item)));
            Marshal.ReleaseComObject(item);
        }
        Marshal.ReleaseComObject(items);
        Marshal.ReleaseComObject(folder);
        return [.. apps.DistinctBy(a => a.Target).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static string Link(IShellItem item)
    {
        var key = new PROPERTYKEY { Id = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), Number = 2 }; // System.Link.TargetParsingPath
        if (item is not IShellItem2 more || more.GetString(in key, out nint text) != 0) return "";
        try { return Marshal.PtrToStringUni(text) ?? ""; }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    private static string? Name(IShellItem item, uint kind)
    {
        if (item.GetDisplayName(kind, out nint text) != 0) return null;
        try { return Marshal.PtrToStringUni(text); }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid id, [MarshalAs(UnmanagedType.Interface)] out object? result);
        [PreserveSig] int GetParent(out nint parent);
        [PreserveSig] int GetDisplayName(uint kind, out nint name);
    }

    [StructLayout(LayoutKind.Sequential)] private struct PROPERTYKEY { public Guid Id; public int Number; }

    [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem2
    {
        void BindToHandler();
        void GetParent();
        void GetDisplayName();
        void GetAttributes();
        void Compare();
        void GetPropertyStore();
        void GetPropertyStoreWithCreateObject();
        void GetPropertyStoreForKeys();
        void GetPropertyDescriptionList();
        void Update();
        void GetProperty();
        void GetCLSID();
        void GetFileTime();
        void GetInt32();
        [PreserveSig] int GetString(in PROPERTYKEY key, out nint text);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint count, out IShellItem? item, out uint fetched);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderItem(in Guid id, uint flags, nint token, in Guid type, [MarshalAs(UnmanagedType.Interface)] out IShellItem? item);
}
