using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App.Pages;

public partial class PrayerPage : PageView
{
    private string _built = "";

    public PrayerPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Change.Click += (_, _) => PickPlace();
        Choose.Click += (_, _) => { if (App.Settings.Current.Worship == WorshipMode.Custom) App.OpenSettings("Ibadah"); else PickPlace(); };
        App.Prayer.Changed += () => { _built = ""; RequestResize(); if (IsShown) Refresh(); };
    }

    private IReadOnlyList<WorshipTime> Today => App.Prayer.Day(DateOnly.FromDateTime(App.Prayer.Now.DateTime));

    public override Size PageSize => App.Prayer.IsReady && Today.Count > 0 ? new(680, 296) : new(560, 208);

    private void PickPlace()
    {
        if (PlacePicker.Pick(App, null) is { } place) App.Settings.Update(s => s.Place = place);
    }

    public override void Refresh()
    {
        var s = App.Settings.Current;
        var times = App.Prayer.IsReady ? Today : [];
        Body.Show(times.Count > 0);
        Empty.Show(times.Count == 0);
        if (times.Count == 0)
        {
            bool custom = s.Worship == WorshipMode.Custom;
            EmptyTitle.Text = custom ? T("Jadwal ibadah masih kosong") : s.Place is null ? T("Pilih kota untuk jadwal salat") : T("Jadwal tidak tersedia di lintang ini");
            EmptyText.Text = custom ? T("Isi waktunya di Pengaturan, bagian Ibadah.") : T("Waktunya dihitung di komputer ini, tanpa internet.");
            Choose.Content = custom ? T("Buka Pengaturan") : T("Pilih kota");
            return;
        }

        var now = App.Prayer.Now;
        var next = App.Prayer.Next(now);
        // Setelah waktu terakhir hari ini, yang berguna adalah jadwal besok.
        bool tomorrow = next is not null && next.At.Date > now.Date;
        if (tomorrow) times = App.Prayer.Day(DateOnly.FromDateTime(next!.At.DateTime));
        bool sky = s.PrayerStyle == PrayerStyle.Sky;
        SkyPart.Show(sky);
        RingPart.Show(!sky);
        if (next is not null)
        {
            var left = next.At - now;
            string title = $"{next.Name}  {PrayerService.Clock(next.At)}", remaining = T("{0} lagi", PrayerService.Left(left));
            if (sky)
            {
                SkyNext.Text = title;
                SkyLeft.Text = remaining;
                double Hour(string key, double fallback) => times.FirstOrDefault(t => t.Key == key)?.At.TimeOfDay.TotalHours ?? fallback;
                Sky.Set(now.TimeOfDay.TotalHours, Hour(nameof(Prayer.Sunrise), 6), Hour(nameof(Prayer.Maghrib), 18),
                    [.. times.Where(t => t.Alerts).Select(t => t.At.TimeOfDay.TotalHours)], next.At.TimeOfDay.TotalHours);
            }
            else
            {
                RingNext.Text = title;
                RingText.Text = remaining;
                RingLeft.Text = left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left.Minutes:00}" : $"{left.Minutes:00}:{left.Seconds:00}";
                var before = App.Prayer.Previous(now)?.At ?? next.At.AddHours(-6);
                Ring.Set((now - before) / (next.At - before), Theme.Accent, Theme.Track);
            }
        }

        string key = $"{next?.Key}|{next?.At}|{now.Day}|{s.Accent}|{Theme.IsLight}";
        if (key == _built) return;
        _built = key;
        Times.Children.Clear();
        foreach (var time in times)
        {
            bool isNext = time.Key == next?.Key && time.At == next.At, passed = time.At <= now;
            var name = Make.Text(time.Name, "Dim", 12.5);
            var clock = new TextBlock { Text = PrayerService.Clock(time.At), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 0) };
            name.HorizontalAlignment = clock.HorizontalAlignment = HorizontalAlignment.Center;
            if (passed || !time.Alerts) clock.Tint("FgDim");
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(name);
            stack.Children.Add(clock);
            var cell = new Border { Child = stack, CornerRadius = new CornerRadius(12) };
            if (isNext) cell.SetResourceReference(Border.BackgroundProperty, "Soft");
            Times.Children.Add(cell);
        }
        bool prayer = s.Worship == WorshipMode.Prayer;
        Change.Show(prayer);
        var day = times[0].At.DateTime;
        string date = tomorrow ? T("Besok") + "  ·  " : "";
        Source.Text = date + (prayer ? $"{s.Place!.Name}  ·  {MethodName(s.PrayerMethod)}  ·  {PrayerTimes.Hijri(day, s.HijriCorrection)}" : T("Jadwal kustom"));
    }

    public static string MethodName(PrayerMethod method) => method switch
    {
        PrayerMethod.Kemenag => T("Kemenag RI"),
        PrayerMethod.Jakim => "JAKIM Malaysia",
        PrayerMethod.Muis => T("MUIS Singapura"),
        PrayerMethod.MuslimWorldLeague => T("Muslim World League"),
        PrayerMethod.Egypt => T("Otoritas Survei Mesir"),
        PrayerMethod.Karachi => T("Universitas Karachi"),
        PrayerMethod.UmmAlQura => T("Umm al-Qura"),
        PrayerMethod.NorthAmerica => "ISNA",
        _ => T("Diyanet Turki"),
    };
}
