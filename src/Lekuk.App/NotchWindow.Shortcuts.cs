using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Control;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Pintasan global dan pesan singkat perangkat (HUD).</summary>
public partial class NotchWindow
{
    private static readonly TimeSpan OpenedByKey = TimeSpan.FromSeconds(12);
    private readonly DispatcherTimer _hudTimer = new() { Interval = TimeSpan.FromSeconds(1.7) };
    private bool _hudShown;
    private double _hudWidth;

    private void InitializeShortcuts()
    {
        ClosedHud.Floating = false;
        OpenHud.Floating = true;
        _hudTimer.Tick += (_, _) => HideHud();
        _app.Hud.Raised += ShowHud;
        _app.Input.Pressed += OnHotkey;
        _app.Input.CapsLock += _app.Hud.CapsLock;
        _app.CloseNotch = () => { EndTyping(true); Controller.ForceClose(); UpdatePin(); };
        _app.OpenPage = OpenPage;
        _app.Translate = text => { OpenPage(NotchPage.Translate); ((TranslatePage)View(NotchPage.Translate)).Use(text); };
    }

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.PinNotch: TogglePin(); break;
            case HotkeyAction.Capture or HotkeyAction.CaptureArea: _app.CloseNotch(); _ = _app.Capture.AreaAsync(); break;
            case HotkeyAction.ReadText: _app.CloseNotch(); _ = _app.Capture.TextAsync(); break;
            case HotkeyAction.Translate: ToggleByKey(NotchPage.Translate); break;
            case HotkeyAction.Today: ToggleByKey(NotchPage.Today); break;
            case HotkeyAction.CaptureFull: _ = _app.Capture.FullAsync(); break;
            case HotkeyAction.AskAi: ToggleByKey(NotchPage.Chat); break;
            case HotkeyAction.Search: ToggleByKey(NotchPage.Search); break;
            case HotkeyAction.ControlCenter: ToggleByKey(NotchPage.Control); break;
            case HotkeyAction.Shelf: ToggleByKey(NotchPage.Shelf); break;
            case HotkeyAction.PowerMenu:
                ToggleByKey(NotchPage.Control);
                if (Controller.IsOpen) ((ControlPage)View(NotchPage.Control)).ShowPower(true);
                break;
            case HotkeyAction.LockScreen: PowerActions.Lock(); break;
            case HotkeyAction.Prompter:
                if (!Controller.IsOpen || _page != NotchPage.Prompter) OpenPage(NotchPage.Prompter);
                _app.Prompter.Toggle();
                break;
        }
    }

    /// <summary>Menekan pintasan yang sama lagi menutup notch.</summary>
    private void ToggleByKey(NotchPage page)
    {
        if (Controller.IsOpen && _page == page && _alert is null) _app.CloseNotch();
        else OpenPage(page);
    }

    /// <summary>Membuka halaman atas permintaan pengguna, juga bila halamannya disembunyikan dari baris navigasi.</summary>
    public void OpenPage(NotchPage page)
    {
        if (!IsVisible) { Show(); Place(); }
        if (_alert is not null) FinishAlert();
        _guest = page;
        if (!Controller.IsOpen) Controller.Peek(_time.Elapsed, OpenedByKey);
        ShowPage(page);
        ArmDelay();
        _view?.OnSelected();
    }

    private void ShowHud(HudMessage message)
    {
        if (!IsVisible) return;
        _hudTimer.Stop();
        _hudTimer.Start();
        bool open = Controller.IsOpen;
        if (open) OpenHud.Update(message, EffectiveFps);
        else _hudWidth = Math.Max(204, ClosedHud.Update(message, _hudShown ? EffectiveFps : 0));
        if (_hudShown && open == OpenHud.IsVisible) { UpdateIdle(); return; }
        _hudShown = true;
        OpenHud.Show(open);
        ClosedHud.Show(!open);
        if (open) Fade(OpenHud, 0, 1);
        else { Fade(ClosedHud, 0, 1); Fade(Idle, null, 0); }
        UpdateIdle();
    }

    private void HideHud()
    {
        _hudTimer.Stop();
        if (!_hudShown) return;
        _hudShown = false;
        if (OpenHud.IsVisible) Fade(OpenHud, null, 0, () => { if (!_hudShown) OpenHud.Show(false); });
        if (ClosedHud.IsVisible) Fade(ClosedHud, null, 0, () => { if (!_hudShown) ClosedHud.Show(false); });
        Fade(Idle, null, 1);
        UpdateIdle();
    }

    private static void Fade(UIElement element, double? from, double to, Action? done = null) => element.Play(OpacityProperty, to, 140, from: from, done: done);
}
