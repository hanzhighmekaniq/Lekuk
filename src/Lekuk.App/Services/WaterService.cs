using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App;

public sealed class WaterService
{
    private readonly SettingsService _settings;
    private readonly AlertService _alerts;
    private readonly WaterBook _book;
    private DateTime? _last, _snooze;
    private DateTime _day;

    public WaterService(SettingsService settings, AlertService alerts, Store store)
    {
        (_settings, _alerts, _book) = (settings, alerts, new(store));
        Load(DateTime.Now);
        settings.Changed += () => Changed?.Invoke();
    }

    public int Total { get; private set; }
    /// <summary>Tujuh hari terakhir, hari ini paling akhir.</summary>
    public IReadOnlyList<(DateTime Day, int Ml)> Week { get; private set; } = [];
    public event Action? Changed;

    public double Progress => Math.Min(1, Total / (double)_settings.Current.WaterGoal);
    public DateTime? Next(DateTime now) => Plan.Next(now, _last, _snooze, Total);

    private WaterPlan Plan
    {
        get
        {
            var s = _settings.Current;
            return new(s.WaterGoal, s.WaterRemind, s.WaterInterval, s.WaterFrom, s.WaterTo);
        }
    }

    public void Add(int ml)
    {
        var now = DateTime.Now;
        _book.Add(ml, now);
        (_last, _snooze) = (now, null);
        Load(now);
        Changed?.Invoke();
    }

    public void Undo() { if (_book.Undo(DateTime.Now)) Reload(); }
    public void Clear() { _book.ClearDay(DateTime.Now); Reload(); }

    public void Tick(DateTime now)
    {
        if (_day != now.Date) { _snooze = null; Reload(); }
        if (!_settings.Current.WaterRemind || Next(now) is not { } next || next > now) return;
        (_last, _snooze) = (now, null);
        var s = _settings.Current;
        _alerts.Show(new(T("Waktunya minum"), T("Baru {0} dari {1} hari ini.", WaterBook.Volume(Total), WaterBook.Volume(s.WaterGoal)), "\uEB42")
        {
            Persistent = s.WaterRepeat,
            RepeatSound = s.WaterRepeat,
            Desktop = s.WaterDesktop,
            Actions = [new($"+ {WaterBook.Volume(s.WaterGlass)}", () => Add(s.WaterGlass)), new(T("Tunda {0} menit", 10), () => _snooze = DateTime.Now.AddMinutes(10))],
        });
    }

    private void Reload()
    {
        _last = null;
        Load(DateTime.Now);
        Changed?.Invoke();
    }

    private void Load(DateTime now)
    {
        _day = now.Date;
        Week = _book.Days(7, now);
        Total = Week[^1].Ml;
        _last ??= _book.Last(now);
    }
}
