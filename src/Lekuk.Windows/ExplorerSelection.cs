using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Berkas yang dipilih di File Explorer atau desktop yang sedang aktif.</summary>
public static class ExplorerSelection
{
    public static bool IsExplorer(nint window) => ForegroundWatch.ClassOf(window) is "CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW";

    /// <summary>Daftar berkas sedang difokuskan, jadi tombol yang ditekan bukan ketikan di kolom nama atau pencarian.</summary>
    public static bool IsListFocused()
    {
        nint window = GetForegroundWindow();
        if (!IsExplorer(window)) return false;
        var info = new GUITHREADINFO { Size = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(window, 0), ref info) || info.Focus == 0 || (info.Flags & 0x4) != 0) return false; // 0x4: menu terbuka
        if (ForegroundWatch.ClassOf(info.Focus) is not ("DirectUIHWND" or "SysListView32")) return false;
        for (nint parent = info.Focus; parent != 0; parent = GetParent(parent))
            if (ForegroundWatch.ClassOf(parent) == "SHELLDLL_DefView") return true;
        return false;
    }

    /// <summary>Alamat berkas pertama yang dipilih, atau null. Dijalankan di thread sendiri karena Explorer bisa lambat menjawab.</summary>
    public static Task<string?> GetAsync()
    {
        nint window = GetForegroundWindow();
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(Read(window)); }
            catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { done.SetResult(null); }
        }) { IsBackground = true, Name = "Pilihan Explorer" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(3)).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : null, TaskScheduler.Default);
    }

    private static string? Read(nint window)
    {
        var windows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
        try
        {
            object? view = ForegroundWatch.ClassOf(window) is "Progman" or "WorkerW" ? Desktop(windows) : Folder(windows, window);
            if (view is null) return null;
            dynamic items = ((dynamic)view).Document.SelectedItems();
            if (items.Count == 0) return null;
            string path = items.Item(0).Path;
            return Path.Exists(path) ? path : null; // tujuan khusus seperti Panel Kontrol tidak punya alamat berkas
        }
        finally { Marshal.FinalReleaseComObject(windows); }
    }

    private static object? Desktop(IShellWindows windows)
    {
        object location = 0, root = null!;
        return windows.FindWindowSW(ref location, ref root, 8, out _, 1);
    }

    private static object? Folder(IShellWindows windows, nint window)
    {
        // Setiap tab Explorer terdaftar dengan jendela yang sama; yang aktif berada paling depan.
        nint tab = FindWindowEx(window, 0, "ShellTabWindowClass", null);
        object? found = null;
        for (int i = 0; i < windows.Count; i++)
        {
            object? item = windows.Item(i);
            if (item is null || (nint)(long)((dynamic)item).HWND != window) continue;
            found = item;
            if (tab == 0 || TabOf(item) == tab) return item;
        }
        return found;
    }

    private static nint TabOf(object item)
    {
        Guid service = new("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = new("00000114-0000-0000-C000-000000000046"); // IShellBrowser, lewat IOleWindow
        if (item is not IServiceProvider provider || provider.QueryService(ref service, ref iid, out object found) != 0) return 0;
        ((IOleWindow)found).GetWindow(out nint window);
        return window;
    }

    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IShellWindows
    {
        int Count { get; }
        [return: MarshalAs(UnmanagedType.IDispatch)] object? Item([MarshalAs(UnmanagedType.Struct)] object index);
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetEnumerator();
        void Register([MarshalAs(UnmanagedType.IDispatch)] object item, int hwnd, int type, out int cookie);
        void RegisterPending(int thread, [MarshalAs(UnmanagedType.Struct)] ref object location, [MarshalAs(UnmanagedType.Struct)] ref object root, int type, out int cookie);
        void Revoke(int cookie);
        void OnNavigate(int cookie, [MarshalAs(UnmanagedType.Struct)] ref object location);
        void OnActivated(int cookie, [MarshalAs(UnmanagedType.VariantBool)] bool active);
        [return: MarshalAs(UnmanagedType.IDispatch)] object? FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object location, [MarshalAs(UnmanagedType.Struct)] ref object root, int type, out int hwnd, int options);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object found);
    }

    [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleWindow
    {
        void GetWindow(out nint window);
        void ContextSensitiveHelp(bool enter);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO { public int Size, Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, nint process);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] private static extern nint GetParent(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string? type, string? title);
}
