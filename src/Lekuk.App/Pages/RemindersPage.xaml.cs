using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core.Daily;
using Microsoft.Win32;

namespace Lekuk.App.Pages;

public partial class RemindersPage : PageView
{
    private bool _stale = true;

    public RemindersPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Entry.Changed += ShowPreview;
        Entry.Submitted += () =>
        {
            if (QuickText.Reminder(Entry.Text) is not { } reminder) return;
            Entry.Text = "";
            App.Reminders.Change((b, now) => b.Add(reminder, now));
        };
        App.Reminders.Changed += () => { _stale = true; if (IsShown) Build(); };
    }

    public override double PageHeight => Ringing.Visibility == Visibility.Visible ? 226 : List.Children.Count == 0 ? 236 : Math.Clamp(50 + 6 + 42 + 26 + Tall(List) + 14, 200, 340);
    public override void Refresh() { if (_stale) Build(); }

    public override void Announce(Alert? alert, Action done)
    {
        Ringing.Show(alert is not null);
        Book.Show(alert is null);
        RequestResize();
        if (alert is null) return;
        (RingText.Text, RingNote.Text) = (alert.Title, alert.Body);
        RingPicture.ImageSource = alert.ImagePath is { } path && File.Exists(path) ? Images.Decode(File.ReadAllBytes(path), 320) : null;
        RingActions.Children.Clear();
        RingActions.Children.Add(Make.Button(T("Selesai"), done, true));
        foreach (var action in alert.Actions)
        {
            var button = Make.Button(action.Label, () => { action.Run(); done(); });
            button.Margin = new Thickness(8, 0, 0, 0);
            RingActions.Children.Add(button);
        }
    }

    private void ShowPreview()
    {
        var reminder = QuickText.Reminder(Entry.Text);
        Preview.Text = Entry.Text.Trim().Length == 0 ? "" : reminder is null ? T("Tambahkan jaraknya, misalnya: setiap 2 jam")
            : ReminderBook.Interval(new(0, "", reminder.EveryMinutes, reminder.At, DateTime.Now, Repeat: reminder.Repeat?.From(DateTime.Now)));
        Preview.Tint(reminder is null ? "FgDim" : "Fg");
    }

    private void Build()
    {
        _stale = false;
        List.Children.Clear();
        foreach (var item in App.Reminders.Book.Items) List.Children.Add(Row(item));
        Empty.Show(List.Children.Count == 0);
        RequestResize();
    }

    private FrameworkElement Row(Reminder item)
    {
        var toggle = new CheckBox { IsChecked = item.Enabled, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        toggle.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(toggle, item.Text);
        toggle.WhenToggled(on => App.Reminders.Change((b, now) => b.Change(item.Id, r => r with { Enabled = on, Last = now })));
        var next = item.Next();
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 6) };
        text.Children.Add(new TextBlock { Text = item.Text, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis }.Own());
        text.Children.Add(Make.Text(item.Enabled ? T("{0}, berikutnya {1}", ReminderBook.Interval(item), next.Date == DateTime.Today ? TaskText.Clock(next) : $"{TaskText.DayInline(next, DateTime.Now)} {TaskText.Clock(next)}")
            : T("{0}, mati", ReminderBook.Interval(item)), "Dim", 12.5));
        if (!item.Enabled) text.Opacity = 0.6;
        var main = new DockPanel();
        main.Children.Add(toggle);
        main.Children.Add(text);

        bool picture = item.Image is { } path && File.Exists(path);
        var image = Make.IconButton(picture ? "\uE8B9" : "\uEB9F", picture ? T("Lepas gambar") : T("Tambah gambar"), () =>
        {
            string? chosen = null;
            if (!picture)
            {
                var dialog = new OpenFileDialog { Title = T("Pilih gambar"), Filter = T("Gambar") + "|*.png;*.jpg;*.jpeg;*.bmp" };
                if (dialog.ShowDialog() != true) return;
                chosen = dialog.FileName;
            }
            App.Reminders.Change((b, _) => b.Change(item.Id, r => r with { Image = chosen }));
        });
        if (picture) image.SetResourceReference(ForegroundProperty, "Accent");
        var delete = Make.IconButton("\uE74D", T("Hapus pengingat"), () =>
        {
            App.Reminders.Change((b, _) => b.Items.RemoveAll(r => r.Id == item.Id));
            Undo.Show(T("Dihapus: {0}", item.Text), () => App.Reminders.Change((b, _) => b.Items.Add(item)));
        });
        return Make.Row(main, null, image, delete);
    }
}
