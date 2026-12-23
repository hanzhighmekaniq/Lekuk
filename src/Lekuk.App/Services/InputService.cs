using System.Windows.Interop;
using Lekuk.Core.Control;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

/// <summary>Pintasan global, tombol Caps Lock, dan tombol untuk pratinjau, lewat satu jendela tak terlihat.</summary>
public sealed class InputService(SettingsService settings) : IDisposable
{
    private HwndSource? _window;
    private Hotkey[] _applied = [];
    private HashSet<HotkeyAction> _taken = [];
    private bool _suspended, _raw, _winDown, _winAlone;

    public event Action<HotkeyAction>? Pressed;
    /// <summary>Nilai barunya; datang setiap kali tombol Caps Lock dilepas.</summary>
    public event Action<bool>? CapsLock;
    /// <summary>Kode tombol dan apakah sedang ditekan; hanya datang bila pratinjau Spasi dinyalakan.</summary>
    public event Action<int, bool>? Key;

    /// <summary>Tombol Windows ditekan sendirian; hanya datang bila pengguna memilih Menu Mulai Lekuk untuk tombol itu.</summary>
    public event Action? WindowsKey;
    /// <summary>Saat aplikasi layar penuh aktif, tombol Windows dibiarkan seperti biasa.</summary>
    public Func<bool> IsFullscreen { get; set; } = () => false;

    /// <summary>Benar bila Windows menolak karena kombinasinya sudah dipakai aplikasi lain.</summary>
    public bool IsTaken(HotkeyAction action) => _taken.Contains(action);

    public void Start()
    {
        _window = new(new HwndSourceParameters("Lekuk.Input") { ParentWindow = -3, WindowStyle = 0 });
        _window.AddHook(OnMessage);
        settings.Changed += Apply;
        SystemEvents.SessionSwitch += OnSession;
        Apply();
    }

    // Setelah Win+L, tombolnya dilepas di layar kunci dan kabarnya tidak pernah sampai ke sini.
    private void OnSession(object sender, SessionSwitchEventArgs e) => _window?.Dispatcher.BeginInvoke(() => _winDown = _winAlone = false);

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
        bool raw = settings.Current.HudCapsLock || settings.Current.SpacePreview || settings.Current.StartWindowsKey;
        if (_raw != raw)
        {
            _raw = raw;
            if (_raw) RawKeys.Start(_window.Handle); else RawKeys.Stop();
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
        else if (message == RawKeys.Message && RawKeys.Read(l, out int key, out bool down))
        {
            if (settings.Current.StartWindowsKey) WatchWindowsKey(key, down);
            if (key == RawKeys.CapsLock) { if (!down && settings.Current.HudCapsLock) CapsLock?.Invoke(RawKeys.IsCapsLockOn()); }
            else if (settings.Current.SpacePreview) Key?.Invoke(key, down);
        }
        return 0;
    }

    // Menu Mulai Windows hanya terbuka bila tidak ada tombol lain selama tombol Windows ditahan. Satu tombol kosong cukup untuk mencegahnya,
    // tanpa memblokir apa pun: Win+E, Win+D, dan pintasan lain tetap bekerja.
    private void WatchWindowsKey(int key, bool down)
    {
        if (key is RawKeys.LeftWindows or RawKeys.RightWindows)
        {
            if (down && !_winDown)
            {
                // Ctrl, Shift, atau Alt yang sudah ditahan berarti kombinasi untuk aplikasi lain.
                (_winDown, _winAlone) = (true, !RawKeys.HasCombination() && !IsFullscreen());
                if (_winAlone) InputSender.Press(RawKeys.Unassigned);
            }
            else if (!down)
            {
                if (_winDown && _winAlone) WindowsKey?.Invoke();
                _winDown = false;
            }
        }
        else if (down && key != RawKeys.Unassigned) _winAlone = false;
    }

    public void Dispose()
    {
        if (_window is null) return;
        SystemEvents.SessionSwitch -= OnSession;
        settings.Changed -= Apply;
        foreach (var old in _applied) GlobalKeys.Unregister(_window.Handle, (int)old.Action);
        if (_raw) RawKeys.Stop();
        _window.Dispose();
    }
}
