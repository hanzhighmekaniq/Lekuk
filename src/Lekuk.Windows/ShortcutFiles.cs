using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Lekuk.Windows;

/// <param name="Id">AppUserModelID yang tertulis di pintasannya; kosong bila tidak ada.</param>
/// <param name="Target">Berkas program tujuannya.</param>
public sealed record ShortcutFile(string Name, string Path, string Id, string Target, string Arguments);

/// <summary>Membaca pintasan .lnk, termasuk yang tersemat di taskbar.</summary>
public static partial class ShortcutFiles
{
    private static readonly Guid AppModel = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Link = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), LinkArguments = new("436F2667-14E2-4FEB-B30A-146C53B5B674");

    public static ShortcutFile Read(string path)
    {
        string full = Path.GetFullPath(path), name = Path.GetFileNameWithoutExtension(full);
        var iid = typeof(IShellItem2).GUID;
        if (SHCreateItemFromParsingName(full, 0, in iid, out var item) != 0 || item is null) return new(name, full, "", "", "");
        try { return new(name, full, Text(item, AppModel, 5), Text(item, Link, 2), Text(item, LinkArguments, 100)); }
        finally { Marshal.ReleaseComObject(item); }
    }

    /// <summary>Aplikasi yang tersemat di taskbar, dengan urutan yang sama seperti di sana. Aplikasi Microsoft Store tidak punya berkas, hanya Id.</summary>
    public static ShortcutFile[] Pinned()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        if (!Directory.Exists(folder)) return [];
        // Folder itu tidak menyimpan urutan. Urutannya ada di registry sebagai deretan nama berkas.
        string even = "", odd = "";
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband"))
            // Teks di alamat ganjil baru terbaca bila mulainya digeser satu byte.
            if (key?.GetValue("Favorites") is byte[] { Length: > 1 } data) (even, odd) = (Encoding.Unicode.GetString(data, 0, data.Length / 2 * 2), Encoding.Unicode.GetString(data, 1, (data.Length - 1) / 2 * 2));
        int Place(string text) => new[] { even, odd }.Select(half => half.IndexOf(text, StringComparison.OrdinalIgnoreCase)).Where(at => at >= 0).DefaultIfEmpty(int.MaxValue).Min();
        var store = new[] { even, odd }.SelectMany(half => StoreId().Matches(half)).Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).Select(id => (At: Place(id), Item: new ShortcutFile("", "", id, "", "")));
        return [.. Directory.GetFiles(folder, "*.lnk").Select(f => (At: Place(Path.GetFileName(f)), Item: Read(f))).Concat(store).OrderBy(p => p.At).ThenBy(p => p.Item.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => p.Item)];
    }

    // Nama paket, 13 huruf penerbit, lalu nama aplikasi di dalam paketnya.
    [GeneratedRegex(@"[A-Za-z0-9.\-]{3,}_[a-hjkmnp-tv-z0-9]{13}![A-Za-z0-9._\-]+")] private static partial Regex StoreId();

    private static string Text(IShellItem2 item, Guid id, int number)
    {
        var key = new PROPERTYKEY { Id = id, Number = number };
        if (item.GetString(in key, out nint text) != 0) return "";
        try { return Marshal.PtrToStringUni(text) ?? ""; }
        finally { Marshal.FreeCoTaskMem(text); }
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

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem2? item);
}
