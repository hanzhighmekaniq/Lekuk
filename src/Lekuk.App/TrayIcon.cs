using Lekuk.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Lekuk.App;

public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly AppServices _app;
    private Drawing.Icon? _image;
    private bool? _light;

    public TrayIcon(NotchWindow window, AppServices app, Action exit)
    {
        _app = app;
        var settings = app.Settings;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(T("Sematkan / lepas notch"), null, (_, _) => window.TogglePin());
        menu.RightToLeft = L.IsRightToLeft ? Forms.RightToLeft.Yes : Forms.RightToLeft.No;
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
        AddLyricsLock(menu, settings);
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
        menu.Items.Add(T("Tutup HanzDeck"), null, (_, _) => exit());

        _icon = new Forms.NotifyIcon { Text = "HanzDeck", ContextMenuStrip = menu };
        Paint();
        _icon.Visible = true;
        app.ThemeChanged += Paint;
        // Cadangan saat notch disembunyikan aplikasi layar penuh, dan untuk peringatan yang memang diminta tampil di Windows.
        app.Alerts.Raised += alert =>
        {
            if (!window.IsVisible || alert.Desktop) _icon.ShowBalloonTip(5000, alert.Title, alert.Body.Length > 0 ? alert.Body : " ", Forms.ToolTipIcon.None);
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) window.TogglePin(); };
    }

    /// <summary>Lirik yang terkunci tembus klik, jadi kuncinya harus bisa dibuka dari luar jendelanya.</summary>
    internal static Forms.ToolStripMenuItem AddLyricsLock(Forms.ContextMenuStrip menu, SettingsService settings)
    {
        var item = new Forms.ToolStripMenuItem("", null, (_, _) => settings.Update(s => s.FloatingLyricsLocked = !s.FloatingLyricsLocked));
        menu.Opening += (_, _) =>
        {
            item.Available = settings.Current.FloatingLyrics;
            item.Text = settings.Current.FloatingLyricsLocked ? T("Buka kunci lirik melayang") : T("Kunci lirik melayang");
        };
        menu.Items.Add(item);
        return item;
    }

    private static void AddChoice(Forms.ToolStripMenuItem parent, string text, Func<bool> isChecked, Action select)
    {
        var item = new Forms.ToolStripMenuItem(text, null, (_, _) => select());
        parent.DropDownOpening += (_, _) => item.Checked = isChecked();
        parent.DropDownItems.Add(item);
    }

    // Taskbar terang butuh ikon gelap, dan sebaliknya.
    private void Paint()
    {
        bool light = Lekuk.Windows.WindowsTheme.TaskbarIsLight();
        if (light == _light) return;
        _light = light;
        var before = _image;
        _icon.Icon = _image = Draw(light ? Drawing.Brushes.Black : Drawing.Brushes.White);
        if (before is not null) { DestroyIcon(before.Handle); before.Dispose(); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);

    private static Drawing.Icon Draw(Drawing.Brush color)
    {
        using var bitmap = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            // Bentuk yang sama dengan logonya; ukurannya genap supaya tetap tajam saat dikecilkan ke 16 piksel.
            foreach (var (column, row) in Ui.Logo.Tiles) g.FillRectangle(color, 2 + column * 10, 2 + row * 10, 8, 8);
        }
        // Ikon hidup selama aplikasi berjalan; Windows membebaskan handle saat proses berakhir.
        return Drawing.Icon.FromHandle(bitmap.GetHicon());
    }

    public void Dispose()
    {
        _app.ThemeChanged -= Paint;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image?.Dispose();
    }
}
