using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private void BuildCalendar()
    {
        var s = _settings.Current;
        Header("Kalender");
        Toggle("Libur nasional dan cuti bersama Indonesia", s.IndonesianHolidays, (x, v) => x.IndonesianHolidays = v);
        Toggle("Hari peringatan internasional", s.InternationalDays, (x, v) => x.InternationalDays = v);
        Choice("Hari pertama pekan", [("Senin", DayOfWeek.Monday), ("Minggu", DayOfWeek.Sunday)], s.WeekStart, (x, v) => x.WeekStart = v);
        Range("Ingatkan acara lebih awal", 0, 60, 5, T(" mnt"), s.EventAlertMinutes, (x, v) => x.EventAlertMinutes = v, 58);
        Header("Kalender yang ditampilkan");
        if (s.Calendars.Length == 0) Note("Belum ada. Tugas berjadwal selalu tampil di kalender.");
        foreach (var source in s.Calendars)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(Move("\uE74D", "Hapus", true, () => { _app.Calendar.Remove(source); Build(); }));
            var show = new SettingsSwitch { Tag = source.Id, IsChecked = source.Enabled, MinWidth = 0, Margin = new Thickness(12, 0, 0, 0) };
            show.WhenToggled(enabled =>
            {
                _settings.Update(x => x.Calendars = [.. x.Calendars.Select(c => c.Id == source.Id ? c with { Enabled = enabled } : c)]);
                _ = _app.Calendar.RefreshAsync();
            });
            panel.Children.Add(show);
            var dot = new Ellipse { Width = 10, Height = 10, Fill = CalendarService.Color(source), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            Row(source.Name, panel, show, _app.Calendar.Status(source), dot);
        }

        Header("Tambah kalender");
        var address = new TextBox().Own();
        AutomationProperties.SetName(address, T("Alamat langganan iCalendar"));
        var add = new Button { Content = T("Langganan"), Margin = new Thickness(8, 0, 0, 0) };
        var line = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(add, Dock.Right);
        line.Children.Add(add);
        line.Children.Add(address);
        Rows.Children.Add(line);
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Opacity = 0.85, Margin = new Thickness(0, 6, 0, 4), Text = T("Tempel alamat https:// atau webcal://. Alamatnya disimpan aman di Windows.") };
        Rows.Children.Add(result);
        add.Click += (_, _) => Subscribe(address.Text, null);
        Action("Berkas .ics dari komputer ini", "Impor", () =>
        {
            var dialog = new OpenFileDialog { Title = T("Pilih berkas kalender"), Filter = "iCalendar|*.ics" };
            if (dialog.ShowDialog(this) != true) return;
            if (_app.Calendar.Import(dialog.FileName) is { } error) result.Text = error; else Build();
        });
        string country = WindowsUser.Country(), name = HomeCountry.Name(country);
        if (HomeCountry.Holidays(country) is { } holidays) Action(T("Hari libur {0}, dari Google", name), "Tambah", () => Subscribe(holidays, T("Hari libur {0}", name)));

        Header("Google Calendar dan Outlook");
        Note("Google: buka calendar.google.com, Setelan, pilih kalendernya, lalu salin \"Alamat rahasia dalam format iCal\".");
        Note("Outlook: buka outlook.com, Setelan, Kalender, Kalender bersama, terbitkan kalender, lalu salin tautan ICS.");
        Note("Dengan cara ini kalender hanya dibaca dan diperbarui tiap 30 menit. Masuk langsung ke akun Google atau Microsoft belum tersedia karena butuh pendaftaran aplikasi atas nama pemiliknya.");

        async void Subscribe(string text, string? name)
        {
            line.IsEnabled = false;
            result.Text = T("Memeriksa alamatnya.");
            string? error = await _app.Calendar.SubscribeAsync(text, name);
            line.IsEnabled = true;
            if (error is null) Build(); else result.Text = error;
        }
    }
}
