using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>
/// Mengakhiri proses tanpa membongkar pustaka satu per satu. Pembaca PDF Windows memakai Direct3D, dan sebagian driver grafis
/// gagal saat dibongkar di akhir proses. Panggil hanya setelah semua data tersimpan.
/// </summary>
public static class ProcessExit
{
    public static void Now(int code) => TerminateProcess(GetCurrentProcess(), code);

    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(nint process, int code);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
}
