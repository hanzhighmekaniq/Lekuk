using Lekuk.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Lekuk.App;

public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon _image = Draw();

    public TrayIcon(NotchWindow window, AppServices app, Action exit)
    {
        var settings = app.Settings;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(T("Sematkan / lepas notch"), null, (_, _) => window.TogglePin());
        menu.Items.Add(T("Pengaturan…"), null, (_, _) => app.OpenSettings());

        menu.Items.Add(T("Cari"), null, (_, _) => app.OpenPage(Core.NotchPage.Search));
        menu.Items.Add(T("Tanya AI"), null, (_, _) => app.OpenPage(Core.NotchPage.Chat));
        menu.Items.Add(T("Tangkap layar"), null, (_, _) => _ = app.Capture.AreaAsync());

        var quiet = new Forms.ToolStripMenuItem(T("Mode tenang"), null, (_, _) => settings.Update(s => s.QuietMode = !s.QuietMode));
        menu.Opening += (_, _) => quiet.Checked = settings.Current.QuietMode;
        menu.Items.Add(quiet);
        var widgets = new Forms.ToolStripMenuItem(T("Tampilkan widget"), null, (_, _) => Widgets.WidgetHost.Enable(app, !settings.Current.WidgetsOn));
        menu.Opening += (_, _) => widgets.Checked = settings.Current.WidgetsOn;
        menu.Items.Add(widgets);
        menu.Items.Add(T("Layar siaga"), null, (_, _) => app.ShowStandby());

        var trigger = new Forms.ToolStripMenuItem(T("Buka dengan"));
        AddChoice(trigger, T("Arahkan mouse"), () => settings.Current.Trigger == NotchTrigger.Hover,
            () => settings.Update(s => s.Trigger = NotchTrigger.Hover));
        AddChoice(trigger, T("Klik"), () => settings.Current.Trigger == NotchTrigger.Click,
            () => settings.Update(s => s.Trigger = NotchTrigger.Click));
        menu.Items.Add(trigger);

        var fps = new Forms.ToolStripMenuItem(T("FPS animasi"));
        foreach (int? rate in new int?[] { null, 30, 60, 120, 144 })
            AddChoice(fps, rate?.ToString() ?? T("Otomatis"), () => settings.Current.Fps == rate,
                () => settings.Update(s => s.Fps = rate));
        menu.Items.Add(fps);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(T("Keluar"), null, (_, _) => exit());

        _icon = new Forms.NotifyIcon { Icon = _image, Text = "Lekuk", ContextMenuStrip = menu, Visible = true };
        // Cadangan saat notch disembunyikan aplikasi layar penuh.
        app.Alerts.Raised += alert =>
        {
            if (!window.IsVisible) _icon.ShowBalloonTip(5000, alert.Title, alert.Body.Length > 0 ? alert.Body : " ", Forms.ToolTipIcon.None);
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) window.TogglePin(); };
    }

    private static void AddChoice(Forms.ToolStripMenuItem parent, string text, Func<bool> isChecked, Action select)
    {
        var item = new Forms.ToolStripMenuItem(text, null, (_, _) => select());
        parent.DropDownOpening += (_, _) => item.Checked = isChecked();
        parent.DropDownItems.Add(item);
    }

    private static Drawing.Icon Draw()
    {
        using var bitmap = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillRectangle(Drawing.Brushes.White, 1, 5, 30, 3);
            g.FillRectangle(Drawing.Brushes.White, 6, 5, 20, 11);
            g.FillEllipse(Drawing.Brushes.White, 6, 8, 16, 16);
            g.FillEllipse(Drawing.Brushes.White, 10, 8, 16, 16);
        }
        // Ikon hidup selama aplikasi berjalan; Windows membebaskan handle saat proses berakhir.
        return Drawing.Icon.FromHandle(bitmap.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }
}
