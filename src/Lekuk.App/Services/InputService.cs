using System.Windows.Interop;
using Lekuk.Core.Control;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Pintasan global dan tombol Caps Lock, lewat satu jendela tak terlihat.</summary>
public sealed class InputService(SettingsService settings) : IDisposable
{
    private HwndSource? _window;
    private Hotkey[] _applied = [];
    private HashSet<HotkeyAction> _taken = [];
    private bool _suspended, _caps;

    public event Action<HotkeyAction>? Pressed;
    /// <summary>Nilai barunya; datang setiap kali tombol Caps Lock dilepas.</summary>
    public event Action<bool>? CapsLock;

    /// <summary>Benar bila Windows menolak karena kombinasinya sudah dipakai aplikasi lain.</summary>
    public bool IsTaken(HotkeyAction action) => _taken.Contains(action);

    public void Start()
    {
        _window = new(new HwndSourceParameters("Lekuk.Input") { ParentWindow = -3, WindowStyle = 0 });
        _window.AddHook(OnMessage);
        settings.Changed += Apply;
        Apply();
    }

    /// <summary>Melepas semua pintasan sementara, supaya kombinasi yang sama bisa ditekan di pengaturan.</summary>
    public void Suspend(bool suspended)
    {
        if (_suspended == suspended) return;
        _suspended = suspended;
        Apply();
    }

    private void Apply()
    {
        if (_window is null) return;
        if (_caps != settings.Current.HudCapsLock)
        {
            _caps = settings.Current.HudCapsLock;
            if (_caps) CapsLockWatch.Start(_window.Handle); else CapsLockWatch.Stop();
        }

        Hotkey[] wanted = _suspended ? [] : settings.Current.Hotkeys;
        if (wanted.SequenceEqual(_applied)) return;
        foreach (var old in _applied) GlobalKeys.Unregister(_window.Handle, (int)old.Action);
        _applied = wanted;
        if (_suspended) return;
        _taken = [];
        foreach (var key in wanted)
            if (key.Combo is { } combo && !GlobalKeys.Register(_window.Handle, (int)key.Action, (uint)combo.Modifiers, (uint)combo.Key)) _taken.Add(key.Action);
    }

    private nint OnMessage(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message == GlobalKeys.Message) Pressed?.Invoke((HotkeyAction)(int)w);
        else if (message == CapsLockWatch.Message && CapsLockWatch.IsReleased(l)) CapsLock?.Invoke(CapsLockWatch.IsOn());
        return 0;
    }

    public void Dispose()
    {
        if (_window is null) return;
        settings.Changed -= Apply;
        foreach (var old in _applied) GlobalKeys.Unregister(_window.Handle, (int)old.Action);
        if (_caps) CapsLockWatch.Stop();
        _window.Dispose();
    }
}
