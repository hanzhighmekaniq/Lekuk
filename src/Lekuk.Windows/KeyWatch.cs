using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Pintasan global.</summary>
public static class GlobalKeys
{
    public const int Message = 0x0312; // WM_HOTKEY
    private const uint NoRepeat = 0x4000;

    /// <returns>Salah bila kombinasinya sudah dipakai aplikasi lain.</returns>
    public static bool Register(nint hwnd, int id, uint modifiers, uint key) => RegisterHotKey(hwnd, id, modifiers | NoRepeat, key);
    public static void Unregister(nint hwnd, int id) => UnregisterHotKey(hwnd, id);

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}

/// <summary>
/// Memberi tahu tombol yang ditekan, untuk Caps Lock dan pratinjau Spasi. Tidak ada tombol yang disimpan atau dicatat,
/// dan berbeda dari pengait keyboard, cara ini tidak pernah memperlambat ketikan.
/// </summary>
public static class RawKeys
{
    public const int Message = 0x00FF; // WM_INPUT
    public const int CapsLock = 0x14, Escape = 0x1B, Space = 0x20, PageUp = 0x21, Down = 0x28, LeftWindows = 0x5B, RightWindows = 0x5C;
    /// <summary>Kode yang tidak dipakai papan ketik mana pun, sehingga aman dikirim.</summary>
    public const ushort Unassigned = 0xE8;

    public static bool Start(nint hwnd) => Register(hwnd, 0x100); // tetap menerima saat aplikasi lain aktif
    public static void Stop() => Register(0, 0x1);

    /// <returns>Salah bila pesannya bukan dari keyboard.</returns>
    public static bool Read(nint lParam, out int key, out bool down)
    {
        int header = Marshal.SizeOf<RAWINPUTHEADER>(), size = Marshal.SizeOf<RAWINPUT>();
        bool ok = GetRawInputData(lParam, 0x10000003, out var input, ref size, header) > 0 && input.Header.Type == 1;
        (key, down) = (input.Key, (input.Flags & 1) == 0);
        return ok;
    }

    public static bool IsCapsLockOn() => (GetKeyState(CapsLock) & 1) == 1;

    /// <summary>Ctrl, Shift, atau Alt sedang ditahan.</summary>
    public static bool HasCombination() => new[] { 0x10, 0x11, 0x12 }.Any(key => GetAsyncKeyState(key) < 0);

    /// <summary>Ctrl, Shift, Alt, atau tombol Windows sedang ditahan.</summary>
    public static bool HasModifier() => HasCombination() || new[] { 0x5B, 0x5C }.Any(key => GetAsyncKeyState(key) < 0);

    private static bool Register(nint hwnd, uint flags)
    {
        var device = new RAWINPUTDEVICE { Page = 1, Usage = 6, Flags = flags, Target = hwnd };
        return RegisterRawInputDevices(ref device, 1, Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    [StructLayout(LayoutKind.Sequential)] private struct RAWINPUTDEVICE { public ushort Page, Usage; public uint Flags; public nint Target; }
    [StructLayout(LayoutKind.Sequential)] private struct RAWINPUTHEADER { public uint Type, Size; public nint Device, Param; }
    [StructLayout(LayoutKind.Sequential)] private struct RAWINPUT { public RAWINPUTHEADER Header; public ushort Code, Flags, Reserved, Key; public uint Message, Extra; public long Padding; }
    [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices(ref RAWINPUTDEVICE device, uint count, int size);
    [DllImport("user32.dll")] private static extern int GetRawInputData(nint handle, uint command, out RAWINPUT data, ref int size, int header);
    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}

/// <summary>
/// Mengambil alih tombol volume supaya indikator bawaan Windows tidak muncul.
/// Berjalan di thread sendiri agar mengetik tidak pernah menunggu tampilan Lekuk.
/// </summary>
public sealed class VolumeKeyHook : IDisposable
{
    public enum VolumeKey { Mute = 0xAD, Down = 0xAE, Up = 0xAF }

    private readonly Thread _thread;
    private readonly HookProc _proc;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private nint _hook;

    /// <param name="pressed">Dipanggil di thread pengait; harus segera kembali.</param>
    public VolumeKeyHook(Action<VolumeKey> pressed)
    {
        _proc = (code, message, data) =>
        {
            if (code == 0)
            {
                int key = Marshal.ReadInt32(data);
                if (key is >= (int)VolumeKey.Mute and <= (int)VolumeKey.Up)
                {
                    if (message is 0x100 or 0x104) pressed((VolumeKey)key);
                    return 1;
                }
            }
            return CallNextHookEx(_hook, code, message, data);
        };
        _thread = new(Run) { IsBackground = true, Name = "Tombol volume" };
        _thread.Start();
        _ready.Wait(2000);
    }

    public bool IsActive => _hook != 0;

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        _hook = SetWindowsHookEx(13, _proc, GetModuleHandle(null), 0);
        _ready.Set();
        while (GetMessage(out _, 0, 0, 0) > 0) { }
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    public void Dispose()
    {
        PostThreadMessage(_threadId, 0x0012, 0, 0);
        _thread.Join(1000);
        _ready.Dispose();
    }

    private delegate nint HookProc(int code, nint message, nint data);
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public nint Hwnd; public uint Message; public nint W, L; public uint Time; public int X, Y; public uint Private; }
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG message, nint hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, nint w, nint l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}
