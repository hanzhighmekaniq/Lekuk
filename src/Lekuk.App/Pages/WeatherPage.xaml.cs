using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core.Daily;

namespace Lekuk.App.Pages;

public partial class WeatherPage : PageView
{
    private string _built = "";

    public WeatherPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Change.Click += (_, _) => PickPlace();
        Choose.Click += (_, _) => { if (App.Weather.State == WeatherState.Offline) App.Weather.Ensure(true); else PickPlace(); };
        App.Weather.Changed += () => { _built = ""; RequestResize(); if (IsShown) Refresh(); };
        App.ThemeChanged += () => _built = "";
    }

    public override Size PageSize => App.Weather.State == WeatherState.Ready ? new(680, 328) : new(560, 208);

    // Kota di halaman ini mengikuti kota salat, kecuali pengguna memilih kota cuaca sendiri.
    private void PickPlace()
    {
        if (PlacePicker.Pick(App, null) is not { } place) return;
        App.Settings.Update(s => { if (s.Place is null) s.Place = place; else s.WeatherPlace = place == s.Place ? null : place; });
        App.Weather.Ensure();
    }

    public override void Refresh()
    {
        App.Weather.Ensure();
        var state = App.Weather.State;
        Body.Show(state == WeatherState.Ready);
        Empty.Show(state != WeatherState.Ready);
        if (App.Weather.Report is not { } r)
        {
            (EmptyTitle.Text, EmptyText.Text) = state switch
            {
                WeatherState.NoPlace => (T("Cuaca di mana?"), T("Pilih kota, lalu prakiraannya muncul di sini.")),
                WeatherState.Loading => (T("Mengambil cuaca"), T("Sebentar.")),
                _ => (T("Cuaca belum bisa diambil"), T("Periksa sambungan internet, lalu coba lagi.")),
            };
            Choose.Content = state == WeatherState.Offline ? T("Coba lagi") : T("Pilih kota");
            Choose.Show(state != WeatherState.Loading);
            return;
        }

        var now = DateTimeOffset.Now;
        bool f = App.Settings.Current.Fahrenheit;
        string key = $"{r.At}|{r.LocalNow(now):yyyyMMddHH}|{f}|{App.Weather.IsStale(now)}";
        if (key == _built) return;
        _built = key;
        Icon.Set(r.Sky, r.IsDay);
        Temperature.Text = OpenMeteo.Degrees(r.Temperature, f);
        Condition.Text = OpenMeteo.Describe(r.Sky, r.IsDay);
        Details.Text = T("Terasa {0}, kelembapan {1}%", OpenMeteo.Degrees(r.FeelsLike, f), r.Humidity) + "\n" + T("Angin {0} km/jam", Math.Round(r.Wind));
        Source.Text = App.Weather.IsStale(now) ? T("{0}  ·  data pukul {1}, belum bisa diperbarui", r.Place, TaskText.Clock(r.At.LocalDateTime))
            : T("{0}  ·  Open-Meteo, pukul {1}", r.Place, TaskText.Clock(r.At.LocalDateTime));

        Hours.Children.Clear();
        foreach (var h in r.Upcoming(now).Take(7))
            Hours.Children.Add(Cell(Hours.Children.Count == 0 ? T("Kini") : TaskText.Clock(h.Time), h.Sky, h.IsDay, OpenMeteo.Degrees(h.Temperature, f), Rain(h.Rain), OpenMeteo.Describe(h.Sky, h.IsDay)));
        Days.Children.Clear();
        foreach (var d in r.Days.Where(d => d.Date >= r.LocalNow(now).Date))
        {
            var cell = Cell(d.Date == r.LocalNow(now).Date ? T("Hari ini") : $"{Capital(ShortDay(d.Date))} {d.Date.Day}", d.Sky, true, $"{OpenMeteo.Degrees(d.Max, f)}  {OpenMeteo.Degrees(d.Min, f)}", Rain(d.Rain), OpenMeteo.Describe(d.Sky, true));
            var card = new Border { Child = cell, CornerRadius = new CornerRadius(12), Margin = new Thickness(2, 0, 2, 0) };
            card.SetResourceReference(Border.BackgroundProperty, "Soft");
            Days.Children.Add(card);
        }

        static string Rain(int? chance) => chance is int c && c >= 10 ? $"{c}%" : "";
    }

    internal static StackPanel Cell(string title, Sky sky, bool isDay, string temperature, string rain, string tip)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Background = System.Windows.Media.Brushes.Transparent, ToolTip = rain.Length > 0 ? T("{0}, kemungkinan hujan {1}", tip, rain) : tip };
        stack.Children.Add(Center(Make.Text(title, "Dim", 12)));
        stack.Children.Add(new WeatherIcon(sky, isDay, 26) { Margin = new Thickness(0, 5, 0, 4) });
        stack.Children.Add(Center(new TextBlock { Text = temperature, FontSize = 13.5, FontWeight = FontWeights.SemiBold }));
        stack.Children.Add(Center(Make.Text(rain.Length > 0 ? rain : " ", "Dim", 11.5)));
        return stack;

        static TextBlock Center(TextBlock text) { text.HorizontalAlignment = HorizontalAlignment.Center; return text; }
    }
}
