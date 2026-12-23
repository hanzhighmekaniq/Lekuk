using System.Globalization;
using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <param name="Short">Dua huruf untuk bar atas, misalnya ID atau EN.</param>
public sealed record InputLanguage(nint Layout, string Name, string Short);

/// <summary>Bahasa dan susunan papan ketik yang terpasang di Windows.</summary>
public static class InputLanguages
{
    public static InputLanguage[] All()
    {
        var layouts = new nint[32];
        int count = GetKeyboardLayoutList(layouts.Length, layouts);
        return [.. layouts.Take(count).Select(Describe)];
    }

    public static int Count => GetKeyboardLayoutList(0, []);

    /// <summary>Bahasa yang sedang dipakai jendela itu; tiap aplikasi bisa berbeda.</summary>
    public static InputLanguage? Current(nint window)
    {
        nint layout = GetKeyboardLayout(GetWindowThreadProcessId(window, out _));
        return layout == 0 ? null : Describe(layout); // jendela terminal tidak melaporkan bahasanya
    }

    public static void Use(nint window, nint layout) => PostMessage(window, 0x50, 0, layout); // WM_INPUTLANGCHANGEREQUEST

    private static InputLanguage Describe(nint layout)
    {
        int language = (int)(layout & 0xFFFF);
        try
        {
            var culture = CultureInfo.GetCultureInfo(language);
            return new(layout, culture.DisplayName, culture.TwoLetterISOLanguageName.ToUpperInvariant());
        }
        catch (CultureNotFoundException) { return new(layout, $"0x{language:X4}", "??"); }
    }

    [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int size, [Out] nint[] layouts);
    [DllImport("user32.dll")] private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint message, nint w, nint l);
}
