using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core.Daily;
using Lekuk.Windows;

namespace Lekuk.App.Pages;

/// <summary>Pesan Lekuk dan notifikasi Windows hari ini.</summary>
public partial class NotificationsPage : PageView
{
    private bool _denied, _seen, _stale = true;
    private int _rows;

    public NotificationsPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Clear.Click += (_, _) =>
        {
            App.Alerts.ClearToday();
            foreach (var n in App.Notices.Today.ToList()) App.Notices.Dismiss(n);
        };
        Quiet.WhenToggled(on => App.Settings.Update(s => s.QuietMode = on));
        Allow.Click += async (_, _) =>
        {
            if (_denied) { Shell.Open("ms-settings:privacy-notifications"); return; }
            _denied = !await App.Notices.EnableAsync();
            Invalidate();
        };
        MouseEnter += (_, _) => _seen = true;
        App.Alerts.TodayChanged += Invalidate;
        App.Notices.Changed += Invalidate;
        App.Settings.Changed += Invalidate;
    }

    public override Size PageSize => new(600, Math.Clamp(50 + 4 + 38 + (_rows == 0 ? 34 : _rows * 46) + (App.Notices.IsOn ? 0 : 68) + 14, 190, 336));

    public override void Refresh() { if (_stale) Build(); }

    protected override void OnShown() => _seen = IsMouseOver;
    public override void OnSelected() => _seen = true;
    // Yang terlewat tetap ditandai selama halamannya terbuka, dan juga bila halaman ini hanya tampil sendiri sebentar.
    protected override void OnHidden() { if (_seen) App.Alerts.SeeAll(); }

    private void Invalidate() { _stale = true; if (IsShown) Build(); }

    private void Build()
    {
        _stale = false;
        Quiet.IsChecked = App.Settings.Current.QuietMode;
        Offer.Show(!App.Notices.IsOn);
        OfferText.Text = _denied ? T("Windows belum memberi izin. Aktifkan akses notifikasi untuk aplikasi desktop di Pengaturan Windows.") : T("Tampilkan juga notifikasi Windows di notch. Isinya hanya dibaca di komputer ini.");
        Allow.Content = _denied ? T("Buka pengaturan") : T("Izinkan");

        var rows = App.Alerts.Today.Select(x => (x.At, Row: Row(x)))
            .Concat(App.Notices.Today.Select(n => (At: n.At.LocalDateTime, Row: Row(n)))).OrderByDescending(x => x.At).ToList();
        List.Children.Clear();
        foreach (var (_, row) in rows) List.Children.Add(row);
        Empty.Show(rows.Count == 0);
        Clear.IsEnabled = rows.Count > 0;
        _rows = rows.Count;
        RequestResize();
    }

    private static FrameworkElement Row(AlertEntry entry)
    {
        var (at, alert, missed) = entry;
        var glyph = Make.Glyph(alert.Icon, 17);
        glyph.Width = 24;
        var time = Time(at);
        if (at.Date != DateTime.Today) time.Text = TaskText.Day(at, DateTime.Now) + ", " + time.Text;
        if (!missed) return Make.Row(Body(glyph, alert.Title, alert.Body), null, time);
        glyph.Tint("Accent");
        time.Text = T("Terlewat, {0}", time.Text);
        time.Tint("Accent");
        return Make.Row(Body(glyph, alert.Title, alert.Body), null, time);
    }

    private FrameworkElement Row(WindowsNotification n)
    {
        FrameworkElement icon;
        if (n.AppId.Length > 0)
        {
            var image = new Image { Width = 22, Height = 22 };
            Make.LoadIcon(image, InstalledApps.Folder + n.AppId, 44);
            icon = image;
        }
        else icon = Make.Glyph("\uE91C", 17);
        icon.Width = 24;
        bool preview = App.Settings.Current.NotificationPreview;
        var close = Make.IconButton("\uE711", T("Hapus notifikasi"), () => App.Notices.Dismiss(n), small: true);
        close.Margin = new Thickness(6, 0, -4, 0);
        var row = Make.Row(Body(icon, preview ? n.Title : n.App, preview ? n.Body.ReplaceLineEndings(" ") : T("Notifikasi baru")), () => App.Notices.Open(n), Time(n.At.LocalDateTime), close);
        row.ToolTip = T("Buka {0}", n.App);
        AutomationProperties.SetName(row, $"{n.App}, {(preview ? n.Title : T("Notifikasi baru"))}");
        return row;
    }

    private static DockPanel Body(FrameworkElement icon, string title, string detail)
    {
        icon.Margin = new Thickness(0, 0, 12, 0);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 8, 6) };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis }.Own());
        if (detail.Length > 0) text.Children.Add(Make.Text(detail, "Dim", 12.5).Own());
        var main = new DockPanel();
        main.Children.Add(icon);
        main.Children.Add(text);
        return main;
    }

    private static TextBlock Time(DateTime at) => Make.Text(TaskText.Clock(at), "Dim", 12);
}
