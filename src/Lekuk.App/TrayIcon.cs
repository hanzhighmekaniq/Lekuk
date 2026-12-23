using Lekuk.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Lekuk.App;

public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon _image = Draw();

    public TrayIcon(NotchWindow window, Action exit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Sematkan / lepas notch", null, (_, _) => window.TogglePin());

        var trigger = new Forms.ToolStripMenuItem("Buka dengan");
        AddChoice(trigger, "Arahkan mouse", () => window.Controller.Trigger == NotchTrigger.Hover,
            () => SetTrigger(window, NotchTrigger.Hover));
        AddChoice(trigger, "Klik", () => window.Controller.Trigger == NotchTrigger.Click,
            () => SetTrigger(window, NotchTrigger.Click));
        menu.Items.Add(trigger);

        var fps = new Forms.ToolStripMenuItem("FPS animasi");
        foreach (int? rate in new int?[] { null, 30, 60, 120, 144 })
            AddChoice(fps, rate?.ToString() ?? "Otomatis", () => window.RequestedFps == rate,
                () => window.RequestedFps = rate);
        menu.Items.Add(fps);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Keluar", null, (_, _) => exit());

        _icon = new Forms.NotifyIcon { Icon = _image, Text = "Lekuk", ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) window.TogglePin(); };
    }

    private static void SetTrigger(NotchWindow window, NotchTrigger trigger)
    {
        window.Controller.ForceClose();
        window.Controller.Trigger = trigger;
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
