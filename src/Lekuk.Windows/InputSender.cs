using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public static class InputSender
{
    private const ushort VK_CONTROL = 0x11, VK_V = 0x56;

    /// <summary>Menekan Ctrl+V di aplikasi yang sedang aktif.</summary>
    public static void Paste() => Press(VK_CONTROL, VK_V);

    public static void Press(params ushort[] keys)
    {
        var inputs = keys.Select(k => Key(k, false)).Concat(keys.Reverse().Select(k => Key(k, true))).ToArray();
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static INPUT Key(ushort key, bool up) => new() { type = 1, ki = new KEYBDINPUT { wVk = key, dwFlags = up ? 2u : 0 } };

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nint dwExtraInfo; private readonly uint _pad1, _pad2; }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public KEYBDINPUT ki; }

    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
}
