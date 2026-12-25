namespace Lekuk.Core.Control;

[Flags] public enum KeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>Kombinasi tombol, ditulis seperti "Ctrl+Alt+N".</summary>
/// <param name="Key">Kode tombol virtual Windows.</param>
public readonly record struct KeyCombo(KeyModifiers Modifiers, int Key)
{
    private static readonly Dictionary<int, string> Names = Build();

    /// <summary>Tanpa Ctrl, Alt, atau Win, hanya tombol fungsi dan Print Screen yang aman dipakai sebagai pintasan global.</summary>
    public bool IsUsable => Names.ContainsKey(Key) && ((Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt | KeyModifiers.Win)) != 0 || Key is >= 0x70 and <= 0x87 or 0x2C);

    public static KeyCombo? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var modifiers = KeyModifiers.None;
        int key = 0;
        foreach (string part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (Enum.TryParse(part, true, out KeyModifiers m) && !char.IsDigit(part[0])) modifiers |= m;
            else if (key == 0) key = Names.FirstOrDefault(n => n.Value.Equals(part, StringComparison.OrdinalIgnoreCase)).Key;
            else return null;
            if (key == 0 && m == KeyModifiers.None) return null;
        }
        return key == 0 ? null : new(modifiers, key);
    }

    public override string ToString() => Join(Names.GetValueOrDefault(Key) ?? "?");

    /// <summary>Untuk ditampilkan, dengan nama tombol dalam bahasa pengguna.</summary>
    public string Display => Join(Key == 0x20 ? T("Spasi") : Names.GetValueOrDefault(Key) ?? "?");

    private string Join(string key)
    {
        var self = this;
        return string.Join("+", new[] { KeyModifiers.Ctrl, KeyModifiers.Alt, KeyModifiers.Shift, KeyModifiers.Win }
            .Where(m => self.Modifiers.HasFlag(m)).Select(m => m.ToString()).Append(key));
    }

    private static Dictionary<int, string> Build()
    {
        var names = new Dictionary<int, string>
        {
            [0x20] = "Space", [0x09] = "Tab", [0x0D] = "Enter", [0x08] = "Backspace", [0x2D] = "Insert", [0x2E] = "Delete", [0x24] = "Home", [0x23] = "End",
            [0x21] = "PageUp", [0x22] = "PageDown", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2C] = "PrintScreen",
            [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
        };
        for (int c = 'A'; c <= 'Z'; c++) names[c] = ((char)c).ToString();
        for (int c = '0'; c <= '9'; c++) names[c] = ((char)c).ToString();
        for (int i = 1; i <= 24; i++) names[0x6F + i] = $"F{i}";
        return names;
    }
}

public enum HotkeyAction { PinNotch, AskAi, Capture, CaptureFull, CaptureArea, Search, ControlCenter, Launcher, Shelf, PowerMenu, LockScreen, Prompter, ReadText, Translate, Today }

public sealed record Hotkey(HotkeyAction Action, string Keys, bool Enabled = true)
{
    public static Hotkey[] Defaults =>
    [
        new(HotkeyAction.PinNotch, "Ctrl+Alt+N"), new(HotkeyAction.AskAi, "Ctrl+Alt+Space"), new(HotkeyAction.Capture, "Ctrl+Shift+A"),
        new(HotkeyAction.CaptureFull, "Ctrl+Shift+3"), new(HotkeyAction.CaptureArea, "Ctrl+Shift+4"), new(HotkeyAction.Search, "Alt+Space"),
        new(HotkeyAction.ControlCenter, "", false), new(HotkeyAction.Launcher, "", false), new(HotkeyAction.Shelf, "", false),
        new(HotkeyAction.PowerMenu, "", false), new(HotkeyAction.LockScreen, "", false), new(HotkeyAction.Prompter, "", false),
        new(HotkeyAction.ReadText, "Ctrl+Shift+2"), new(HotkeyAction.Translate, "", false), new(HotkeyAction.Today, "", false),
    ];

    /// <summary>Null bila belum diisi atau dimatikan.</summary>
    public KeyCombo? Combo => Enabled && KeyCombo.Parse(Keys) is { IsUsable: true } combo ? combo : null;

    /// <summary>Tepat satu isian untuk setiap tindakan, menurut urutan bawaan.</summary>
    public static Hotkey[] Normalize(Hotkey[]? saved) =>
        [.. Defaults.Select(d => (saved ?? []).LastOrDefault(h => h?.Action == d.Action) is { } found ? found with { Keys = KeyCombo.Parse(found.Keys)?.ToString() ?? "" } : d)];
}
