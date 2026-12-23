namespace Lekuk.Core;

public enum NotchTheme { Windows, Dark, Light }
public enum NotchStyle { Attached, Floating }
public enum IdleSlot { Empty, Clock, Date, Battery, Cpu, Ram }
public enum StatusRing { None, Battery }
public enum NotchPage { Home, Ai, System }

/// <summary>Semua pengaturan pengguna. <see cref="Normalize"/> menjaga nilainya tetap wajar.</summary>
public sealed class AppSettings
{
    public static readonly int[] ScaleChoices = [100, 115, 130, 150];
    public static readonly int[] FpsChoices = [30, 60, 120, 144];
    public static readonly string[] AccentChoices = ["#34C759", "#0A84FF", "#FF9F0A", "#FF6482", "#BF5AF2"];

    public NotchTheme Theme { get; set; } = NotchTheme.Dark;
    public string Accent { get; set; } = AccentChoices[0];
    public NotchStyle Style { get; set; } = NotchStyle.Attached;
    public int TopMargin { get; set; } = 8;
    public int ClosedHeight { get; set; } = 34;
    public int OpacityPercent { get; set; } = 100;
    public int ScalePercent { get; set; } = 100;

    public IdleSlot LeftSlot { get; set; } = IdleSlot.Clock;
    public IdleSlot CenterSlot { get; set; } = IdleSlot.Empty;
    public IdleSlot RightSlot { get; set; } = IdleSlot.Battery;
    public StatusRing Ring { get; set; } = StatusRing.None;

    public NotchTrigger Trigger { get; set; } = NotchTrigger.Hover;
    public bool RememberLastPage { get; set; }
    public NotchPage LastPage { get; set; } = NotchPage.Home;
    public bool HideOnFullscreen { get; set; } = true;
    public bool ShowAiInBar { get; set; } = true;
    public bool PeekWhenAttention { get; set; } = true;
    public bool PeekWhenDone { get; set; } = true;

    /// <summary>Null berarti otomatis mengikuti monitor.</summary>
    public int? Fps { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    public AppSettings Normalize()
    {
        TopMargin = Math.Clamp(TopMargin, 0, 24);
        ClosedHeight = Math.Clamp(ClosedHeight, 28, 44);
        OpacityPercent = Math.Clamp(OpacityPercent, 40, 100);
        if (!ScaleChoices.Contains(ScalePercent)) ScalePercent = 100;
        if (Fps is int fps && !FpsChoices.Contains(fps)) Fps = null;
        if (!AccentChoices.Contains(Accent)) Accent = AccentChoices[0];
        return this;
    }
}
