using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>Kunci, tidur, keluar akun, mulai ulang, dan matikan di dalam panel kecil.</summary>
public static class PowerMenu
{
    /// <summary>Klik ganda bukan persetujuan: klik keduanya diabaikan.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime);

    public static void Fill(Flyout menu)
    {
        long ready = Environment.TickCount64 + (long)Settle.TotalMilliseconds;
        Add("\uE72E", T("Kunci"), PowerActions.Lock, false);
        Add("\uE708", T("Tidur"), PowerActions.Sleep, false);
        Add("\uF3B1", T("Keluar akun"), PowerActions.SignOut, true);
        Add("\uE777", T("Mulai ulang"), PowerActions.Restart, true);
        Add("\uE7E8", T("Matikan"), PowerActions.ShutDown, true);

        // Yang menutup pekerjaan pengguna butuh klik kedua dalam tiga detik.
        void Add(string icon, string label, Action run, bool confirm)
        {
            Button row = null!;
            var armed = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            armed.Tick += (_, _) => Arm(false);
            row = menu.Item(icon, label, () =>
            {
                if (Environment.TickCount64 < ready) return;
                ready = Environment.TickCount64 + (long)Settle.TotalMilliseconds;
                if (confirm && !armed.IsEnabled) { Arm(true); return; }
                armed.Stop();
                menu.Close();
                run();
            }, true);
            menu.Closed += armed.Stop;

            void Arm(bool on)
            {
                armed.Stop();
                if (on) armed.Start();
                menu.Rename(row, on ? T("Klik lagi untuk {0}", label.ToLower(L.Culture)) : label);
                if (on) row.Background = Theme.DeepRed; else row.Background = Brushes.Transparent;
                if (on) row.Foreground = Brushes.White; else row.ClearValue(Control.ForegroundProperty);
            }
        }
    }
}
