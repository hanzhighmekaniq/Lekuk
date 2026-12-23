using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Pages;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private void BuildDaily()
    {
        var s = _settings.Current;
        Header("Tugas");
        Toggle("Ingatkan saat mulai dan tenggat", s.TaskAlerts, (x, v) => x.TaskAlerts = v);
        Range("Pengingat tugas seharian", 4, 20, 1, ".00", s.TaskMorningHour, (x, v) => x.TaskMorningHour = v);
        Header("Air minum");
        Choice("Tampilan", [("Cincin", WaterStyle.Ring), ("Klasik, gelas", WaterStyle.Classic)], s.WaterStyle, (x, v) => x.WaterStyle = v);
        Range("Target harian", 500, 6000, 250, " ml", s.WaterGoal, (x, v) => x.WaterGoal = v, 66);
        Range("Sekali minum", 50, 1000, 50, " ml", s.WaterGlass, (x, v) => x.WaterGlass = v, 66);
        Toggle("Ingatkan minum", s.WaterRemind, (x, v) => x.WaterRemind = v);
        Range("Jarak pengingat", 15, 240, 15, T(" mnt"), s.WaterInterval, (x, v) => x.WaterInterval = v, 66);
        Range("Aktif mulai pukul", 0, 22, 1, ".00", s.WaterFrom, (x, v) => x.WaterFrom = v);
        Range("Aktif sampai pukul", 1, 24, 1, ".00", s.WaterTo, (x, v) => x.WaterTo = v);
        Toggle("Ulangi bunyi sampai ditanggapi", s.WaterRepeat, (x, v) => x.WaterRepeat = v);
        Action("Catatan air hari ini", "Kosongkan", _app.Water.Clear);
        Header("Keuangan");
        Entry("Simbol mata uang", "Rp", s.Currency, (x, v) => x.Currency = v, v => v.Length is > 0 and <= 5);
        Note("Catatan keuangan hanya tersimpan di komputer ini dan tidak terhubung ke akun mana pun.");
    }

    private void BuildWorship()
    {
        var s = _settings.Current;
        Header("Ibadah");
        Choice("Jadwal", [("Salat", WorshipMode.Prayer), ("Kustom", WorshipMode.Custom)], s.Worship, (x, v) => { x.Worship = v; Dispatcher.BeginInvoke(Build); });
        Choice("Tampilan", [("Langit", PrayerStyle.Sky), ("Cincin", PrayerStyle.Ring)], s.PrayerStyle, (x, v) => x.PrayerStyle = v);
        if (s.Worship == WorshipMode.Custom)
        {
            var box = new TextBox { AcceptsReturn = true, MinHeight = 130, Text = string.Join('\n', s.CustomTimes.Select(t => $"{t.Name} {t.At.ToString("HH.mm", Culture)}")), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            System.Windows.Automation.AutomationProperties.SetName(box, T("Jadwal kustom"));
            box.LostKeyboardFocus += (_, _) => _settings.Update(x => x.CustomTimes = ReadTimes(box.Text));
            Rows.Children.Add(box);
            Note("Satu jadwal per baris, misalnya: Doa pagi 05.30");
        }
        else
        {
            Choice("Metode perhitungan", [.. Enum.GetValues<PrayerMethod>().Select(m => (PrayerPage.MethodName(m), m))], s.PrayerMethod, (x, v) => x.PrayerMethod = v);
            Choice("Asar", [("Syafii, Maliki, Hanbali", false), ("Hanafi", true)], s.HanafiAsr, (x, v) => x.HanafiAsr = v);
            Range("Koreksi tanggal Hijriah", -2, 2, 1, T(" hari"), s.HijriCorrection, (x, v) => x.HijriCorrection = v, 58);
        }
        Header("Pengingat");
        Toggle("Ingatkan saat waktunya tiba", s.PrayerAlerts, (x, v) => x.PrayerAlerts = v);
        Range("Ingatkan lebih awal", 0, 60, 5, T(" mnt"), s.PrayerEarlyMinutes, (x, v) => x.PrayerEarlyMinutes = v, 58);
        Toggle("Hitung mundur 15 menit terakhir di bilah", s.PrayerInBar, (x, v) => x.PrayerInBar = v);
        Choice("Suara", [("Nada pengingat", PrayerSound.Tone), ("Berkas sendiri", PrayerSound.File), ("Tanpa suara", PrayerSound.None)], s.PrayerSound, (x, v) => { x.PrayerSound = v; Dispatcher.BeginInvoke(Build); });
        if (s.PrayerSound == PrayerSound.File)
        {
            Action(s.PrayerSoundFile.Length > 0 ? System.IO.Path.GetFileName(s.PrayerSoundFile) : "Belum ada berkas suara", "Pilih berkas", () =>
            {
                var dialog = new OpenFileDialog { Title = T("Pilih suara"), Filter = T("Suara") + "|*.mp3;*.wav;*.m4a;*.wma;*.flac" };
                if (dialog.ShowDialog(this) != true) return;
                _settings.Update(x => x.PrayerSoundFile = dialog.FileName);
                Build();
            });
            Range("Volume", 0, 100, 5, "%", s.PrayerVolume, (x, v) => x.PrayerVolume = v);
            Toggle("Jeda musik selama suara diputar", s.PrayerPauseMusic, (x, v) => x.PrayerPauseMusic = v);
        }
        Note("Lekuk tidak menyertakan rekaman azan. Pilih berkas azan milikmu sendiri bila ingin memakainya.");
        if (s.Worship == WorshipMode.Prayer)
        {
            Header("Koreksi waktu");
            foreach (var prayer in Enum.GetValues<Prayer>())
                Range(PrayerTimes.Name(prayer), -30, 30, 1, T(" mnt"), s.PrayerCorrections[(int)prayer],
                    (x, v) => x.PrayerCorrections = [.. x.PrayerCorrections.Select((old, i) => i == (int)prayer ? v : old)], 58);
        }
    }

    private void BuildPlace()
    {
        var s = _settings.Current;
        Header("Lokasi dan cuaca");
        Action(s.Place is { } p ? T("Kota: {0}", p.Name) : "Kota belum dipilih", "Pilih kota", () => Pick((x, v) => x.Place = v));
        Note("Dipakai untuk jadwal salat dan cuaca. Hanya koordinat kota ini yang dikirim ke open-meteo.com saat mengambil cuaca.");
        Action(s.WeatherPlace is { } w ? T("Kota khusus cuaca: {0}", w.Name) : "Kota cuaca: sama dengan di atas", s.WeatherPlace is null ? "Pilih kota lain" : "Samakan", () =>
        {
            if (s.WeatherPlace is null) Pick((x, v) => x.WeatherPlace = v);
            else { _settings.Update(x => x.WeatherPlace = null); Build(); }
        });
        Choice("Satuan suhu", [("Celsius", false), ("Fahrenheit", true)], s.Fahrenheit, (x, v) => x.Fahrenheit = v);

        void Pick(Action<AppSettings, Place> set)
        {
            if (PlacePicker.Pick(_app, this) is not { } place) return;
            _settings.Update(x => set(x, place));
            Build();
        }
    }

    private static CustomTime[] ReadTimes(string text) =>
    [
        .. text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => System.Text.RegularExpressions.Regex.Match(line, @"^(?<n>.+?)\s+(?<h>\d{1,2})[.:](?<m>\d{2})$"))
            .Where(m => m.Success && int.Parse(m.Groups["h"].Value) < 24 && int.Parse(m.Groups["m"].Value) < 60)
            .Select(m => new CustomTime(m.Groups["n"].Value.TrimEnd(',', '-', ':', ' '), new TimeOnly(int.Parse(m.Groups["h"].Value), int.Parse(m.Groups["m"].Value)))),
    ];
}
