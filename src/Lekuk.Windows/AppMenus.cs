using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <param name="Shortcut">Pintasan yang tertulis di menunya, misalnya Ctrl+S.</param>
/// <param name="Command">0 bila hanya membuka submenu.</param>
public sealed record MenuEntry(string Text, string Shortcut, int Command, nint Submenu, bool IsEnabled, bool IsChecked, bool IsSeparator);

/// <summary>
/// Menu klasik (File, Edit, …) milik jendela lain. Hanya aplikasi yang memakai menu bawaan Windows yang punya;
/// aplikasi modern menggambar menunya sendiri dan tidak bisa dibaca.
/// </summary>
public static class AppMenus
{
    public static MenuEntry[] Top(nint window) => GetMenu(window) is var menu and not 0 ? Read(menu) : [];

    /// <summary>Meminta aplikasinya memperbarui isi submenu ini, lalu membacanya.</summary>
    public static MenuEntry[] Open(nint window, nint submenu, int position)
    {
        SendMessageTimeout(window, 0x117, submenu, position, 2, 250, out _); // WM_INITMENUPOPUP
        return Read(submenu);
    }

    /// <returns>Salah bila Windows menolaknya, yaitu untuk aplikasi yang berjalan sebagai administrator.</returns>
    public static bool Run(nint window, int command) => PostMessage(window, 0x111, command & 0xFFFF, 0); // WM_COMMAND

    private static MenuEntry[] Read(nint menu)
    {
        int count = Math.Min(GetMenuItemCount(menu), 60);
        var found = new List<MenuEntry>();
        for (int i = 0; i < count; i++)
        {
            nint text = Marshal.AllocHGlobal(512);
            try
            {
                var info = new MENUITEMINFO { Size = Marshal.SizeOf<MENUITEMINFO>(), Mask = 0x147, Text = text, Length = 255 }; // FTYPE, ID, SUBMENU, STATE, STRING
                Marshal.WriteInt16(text, 0);
                if (!GetMenuItemInfo(menu, i, true, ref info)) continue;
                string[] parts = (Marshal.PtrToStringUni(text) ?? "").Split('\t');
                bool separator = (info.Type & 0x800) != 0;
                string label = parts[0].Replace("&&", "\0").Replace("&", "").Replace('\0', '&').Trim();
                if (label.Length == 0 && !separator) continue; // gambar yang digambar sendiri oleh aplikasinya
                found.Add(new(label, parts.Length > 1 ? parts[1] : "", info.Submenu == 0 ? info.Id : 0, info.Submenu, (info.State & 3) == 0, (info.State & 8) != 0, separator));
            }
            finally { Marshal.FreeHGlobal(text); }
        }
        return [.. found];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MENUITEMINFO { public int Size; public uint Mask, Type, State; public int Id; public nint Submenu, Checked, Unchecked, Data, Text; public int Length; public nint Picture; }
    [DllImport("user32.dll")] private static extern nint GetMenu(nint hwnd);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll", EntryPoint = "GetMenuItemInfoW")] private static extern bool GetMenuItemInfo(nint menu, int item, bool byPosition, ref MENUITEMINFO info);
    [DllImport("user32.dll")] private static extern nint SendMessageTimeout(nint hwnd, uint message, nint w, nint l, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint message, nint w, nint l);
}
