using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Lekuk.Core.Daily;
using Lekuk.Windows;

namespace Lekuk.App;

public partial class PlacePicker : Window
{
    private readonly OpenMeteo _source;
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private CancellationTokenSource _cancel = new();
    private Place? _result;

    private PlacePicker(OpenMeteo source)
    {
        _source = source;
        ThemeMode = ThemeMode.System;
        InitializeComponent();
        Loaded += (_, _) => Search.Focus();
        Closed += (_, _) => _cancel.Cancel();
        Search.TextChanged += (_, _) => { _wait.Stop(); _wait.Start(); };
        _wait.Tick += (_, _) => { _wait.Stop(); Find(); };
        List.SelectionChanged += (_, _) => UseButton.IsEnabled = List.SelectedItem is not null;
        List.MouseDoubleClick += (_, _) => Finish(List.SelectedItem as Place);
        UseButton.Click += (_, _) => Finish(List.SelectedItem as Place);
        HereButton.Click += async (_, _) =>
        {
            HereButton.IsEnabled = false;
            Status.Text = T("Membaca lokasi.");
            if (await LocationReader.ReadAsync() is { } here)
                Finish(new(T("Lokasi saya"), Math.Round(here.Latitude, 3), Math.Round(here.Longitude, 3), "", Math.Round(here.Elevation)));
            else
            {
                HereButton.IsEnabled = true;
                Status.Text = T("Lokasi tidak tersedia. Izinkan aplikasi desktop di Pengaturan Windows, Privasi, Lokasi, atau cari nama kota.");
            }
        };
    }

    public static Place? Pick(AppServices app, Window? owner)
    {
        var picker = new PlacePicker(app.Weather.Source) { Owner = owner };
        if (owner is null) picker.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        picker.ShowDialog();
        return picker._result;
    }

    private async void Find()
    {
        _cancel.Cancel();
        var cancel = (_cancel = new()).Token;
        try
        {
            var found = await _source.FindAsync(Search.Text, Culture.TwoLetterISOLanguageName, cancel);
            if (cancel.IsCancellationRequested) return;
            List.ItemsSource = found;
            if (found.Count > 0) List.SelectedIndex = 0;
            Status.Text = found.Count > 0 || Search.Text.Trim().Length < 2 ? "" : T("Kota tidak ditemukan. Coba ejaan lain.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException) { Status.Text = T("Tidak bisa mencari. Periksa sambungan internet."); }
    }

    private void Finish(Place? place)
    {
        if (place is null) return;
        _result = place;
        Close();
    }
}
