namespace Lekuk.Core;

public enum NotchTrigger { Hover, Click }

/// <summary>Menentukan kapan notch terbuka. Waktu diberikan dari luar agar mudah diuji.</summary>
public sealed class NotchController
{
    public static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(90);
    public static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(280);

    private TimeSpan? _due;
    private bool _target;
    private bool _pointerInside;

    public NotchTrigger Trigger { get; set; } = NotchTrigger.Hover;
    public bool IsOpen { get; private set; }
    public bool IsPinned { get; private set; }
    /// <summary>Selama benar, misalnya saat mengetik, notch tidak menutup sendiri.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>Waktu saat <see cref="Tick"/> perlu dipanggil, atau null bila tidak ada yang ditunggu.</summary>
    public TimeSpan? Due => _due;

    public event Action<bool>? OpenChanged;

    public void PointerEntered(TimeSpan now)
    {
        _pointerInside = true;
        _due = null;
        if (!IsOpen && Trigger == NotchTrigger.Hover)
            Schedule(true, now + OpenDelay);
    }

    public void PointerLeft(TimeSpan now)
    {
        _pointerInside = false;
        _due = null;
        if (IsOpen && !IsPinned && !IsHeld)
            Schedule(false, now + CloseDelay);
    }

    /// <summary>Klik membuka notch, dan pada mode klik juga menutupnya. Menyematkan hanya lewat <see cref="TogglePin"/>.</summary>
    public void Clicked(TimeSpan now)
    {
        _due = null;
        if (Trigger == NotchTrigger.Click)
        {
            if (IsHeld) return;
            IsPinned = false;
            SetOpen(!IsOpen);
            return;
        }
        SetOpen(true);
        if (!_pointerInside && !IsPinned && !IsHeld) Schedule(false, now + CloseDelay);
    }

    public void TogglePin()
    {
        _due = null;
        IsPinned = !IsPinned;
        SetOpen(IsPinned || _pointerInside);
    }

    public void SetHeld(bool held, TimeSpan now)
    {
        if (IsHeld == held) return;
        IsHeld = held;
        _due = null;
        if (!held && IsOpen && !IsPinned && !_pointerInside) Schedule(false, now + CloseDelay);
    }

    /// <summary>Membuka sebentar tanpa diminta; mouse yang masuk membuatnya tetap terbuka.</summary>
    public void Peek(TimeSpan now, TimeSpan duration)
    {
        if (IsOpen) return;
        SetOpen(true);
        if (!_pointerInside) Schedule(false, now + duration);
    }

    public void ForceClose()
    {
        _due = null;
        IsPinned = IsHeld = false;
        SetOpen(false);
    }

    public void Tick(TimeSpan now)
    {
        if (_due is not TimeSpan due || now < due) return;
        _due = null;
        SetOpen(_target);
    }

    private void Schedule(bool open, TimeSpan due)
    {
        _target = open;
        _due = due;
    }

    private void SetOpen(bool open)
    {
        if (IsOpen == open) return;
        IsOpen = open;
        OpenChanged?.Invoke(open);
    }
}
