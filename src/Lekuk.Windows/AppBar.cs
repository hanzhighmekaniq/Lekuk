using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Menyisakan tempat di tepi layar, sehingga jendela maksimal berhenti di sana. Caranya sama dengan taskbar.</summary>
public sealed class AppBar(nint hwnd)
{
    /// <summary>Dikirim Windows ke jendelanya saat tempatnya perlu dihitung ulang (w = 1).</summary>
    public static readonly int Message = RegisterWindowMessage("Lekuk.AppBar");
    /// <summary>Disiarkan setelah Explorer dijalankan ulang; semua tempat yang sudah dipesan hilang.</summary>
    public static readonly int ExplorerStarted = RegisterWindowMessage("TaskbarCreated");

    private bool _added;
    private (bool Top, MonitorBounds Monitor, int Thickness) _asked;
    private ScreenRect _granted;

    /// <returns>Tempat yang diberikan Windows, dalam piksel; di atas taskbar bila taskbar tampak.</returns>
    public ScreenRect Reserve(bool top, MonitorBounds monitor, int thickness, bool again = false)
    {
        if (_added && !again && _asked == (top, monitor, thickness)) return _granted;
        var data = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Window = hwnd, Callback = (uint)Message, Edge = top ? 1u : 3u };
        // Windows juga menjawab gagal bila jendelanya masih terdaftar, misalnya setelah skala layar berubah. Keduanya berarti tempatnya harus dilepas nanti.
        if (!_added) SHAppBarMessage(0, ref data);
        _added = true;
        (data.Left, data.Top, data.Right, data.Bottom) = (monitor.Left, monitor.Top, monitor.Left + monitor.Width, monitor.Top + monitor.Height);
        if (top) data.Bottom = data.Top + thickness; else data.Top = data.Bottom - thickness;
        SHAppBarMessage(2, ref data);
        // Windows hanya menggeser tepi yang bertabrakan; tebalnya ditentukan sendiri.
        if (top) data.Bottom = data.Top + thickness; else data.Top = data.Bottom - thickness;
        var wanted = new ScreenRect(data.Left, data.Top, data.Right - data.Left, data.Bottom - data.Top);
        if (wanted != _granted || _asked.Top != top) SHAppBarMessage(3, ref data);
        _asked = (top, monitor, thickness);
        return _granted = wanted;
    }

    /// <summary>Dipanggil setelah Explorer mulai lagi, sebelum memesan tempat yang baru.</summary>
    public void Forget() => (_added, _granted) = (false, default);

    public void Release()
    {
        if (!_added) return;
        _added = false;
        _granted = default;
        var data = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Window = hwnd };
        SHAppBarMessage(1, ref data);
    }

    [StructLayout(LayoutKind.Sequential)] private struct APPBARDATA { public int Size; public nint Window; public uint Callback, Edge; public int Left, Top, Right, Bottom; public nint Param; }
    [DllImport("shell32.dll")] private static extern nint SHAppBarMessage(uint message, ref APPBARDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
}
