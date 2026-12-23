using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core.Daily;

namespace Lekuk.App.Pages;

public partial class TasksPage : PageView
{
    private TaskItem? _editing;
    private bool _stale = true;
    private DateTime _builtAt;

    public TasksPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Entry.Changed += ShowPreview;
        Entry.Submitted += Save;
        App.Tasks.Changed += () => { _stale = true; if (IsShown) Build(); };
        ShowPreview();
    }

    public override Size PageSize => new(560, 340);

    // Kelompoknya bergeser seiring waktu, misalnya dari hari ini menjadi terlambat.
    public override void Refresh() { if (_stale || DateTime.Now - _builtAt > TimeSpan.FromSeconds(30)) Build(); }

    public override bool OnEscape()
    {
        if (_editing is null) return false;
        Edit(null);
        return true;
    }

    private void Save()
    {
        if (Entry.Text.Trim().Length == 0) return;
        var editing = _editing;
        var task = QuickText.Task(Entry.Text, DateTime.Now);
        _editing = null;
        Entry.Text = "";
        App.Tasks.Change((b, now) => { if (editing is null) b.Add(task, now); else b.Update(editing.Id, task, now); });
    }

    private void Edit(TaskItem? task)
    {
        _editing = task;
        Entry.Text = task is null ? "" : TaskText.Editable(task);
        if (task is not null) { App.FocusField(Entry.Box); Entry.Box.CaretIndex = Entry.Text.Length; }
        ShowPreview();
        Build();
    }

    private void ShowPreview()
    {
        var now = DateTime.Now;
        string schedule = Entry.Text.Trim().Length > 0 ? TaskText.Schedule(QuickText.Task(Entry.Text, now), now) : "";
        Preview.Text = Entry.Text.Length == 0 ? "" : schedule.Length > 0 ? T("Jadwal: {0}", schedule) : _editing is null ? T("Tanpa jadwal. Enter untuk menambah.") : T("Tanpa jadwal. Enter untuk menyimpan.");
        Preview.Tint(schedule.Length > 0 ? "Fg" : "FgDim");
    }

    private void Build()
    {
        (_stale, _builtAt) = (false, DateTime.Now);
        var now = _builtAt;
        List.Children.Clear();
        foreach (var group in App.Tasks.Book.Open.GroupBy(t => t.Group(now)).OrderBy(g => g.Key))
        {
            Heading(group.Key switch
            {
                TaskGroup.Overdue => T("Terlambat"), TaskGroup.Today => T("Hari ini"), TaskGroup.Tomorrow => T("Besok"),
                TaskGroup.Later => T("Mendatang"), _ => T("Tanpa jadwal"),
            });
            foreach (var task in group) List.Children.Add(Row(task, now, group.Key));
        }
        var done = App.Tasks.Book.RecentDone(5);
        if (done.Count > 0)
        {
            Heading(T("Selesai"));
            foreach (var task in done) List.Children.Add(Row(task, now, TaskGroup.Someday));
        }
        Empty.Show(List.Children.Count == 0);

        void Heading(string text)
        {
            var heading = Make.Text(text, "Dim", 12.5);
            heading.Margin = new Thickness(13, List.Children.Count == 0 ? 0 : 10, 0, 3);
            List.Children.Add(heading);
        }
    }

    private FrameworkElement Row(TaskItem task, DateTime now, TaskGroup group)
    {
        bool done = task.Done is not null;
        var check = new CheckBox { IsChecked = done, Margin = new Thickness(-4, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        check.SetResourceReference(StyleProperty, "RoundCheck");
        AutomationProperties.SetName(check, done ? T("Belum selesai: {0}", task.Title) : T("Selesaikan: {0}", task.Title));
        check.Click += (_, e) => { e.Handled = true; App.Tasks.Change((b, t) => b.SetDone(task.Id, !done, t)); };
        var title = new TextBlock { Text = task.Title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (done) { title.TextDecorations = TextDecorations.Strikethrough; title.Tint("FgFaint"); }
        else if (_editing?.Id == task.Id) title.FontWeight = FontWeights.SemiBold;
        var main = new DockPanel();
        main.Children.Add(check);
        main.Children.Add(title);

        var schedule = Make.Text(done ? "" : TaskText.Schedule(task, now));
        schedule.Margin = new Thickness(12, 0, 0, 0);
        if (group == TaskGroup.Overdue) schedule.Foreground = Theme.IsLight ? Theme.DeepRed : Theme.Red;
        var delete = Make.IconButton("\uE74D", T("Hapus tugas"), () =>
        {
            App.Tasks.Change((b, _) => b.Delete(task.Id));
            Undo.Show(T("Dihapus: {0}", task.Title), () => App.Tasks.Change((b, _) => b.Restore(task)));
        }, true);
        delete.Margin = new Thickness(6, 0, -6, 0);
        delete.Show(false);
        var row = Make.Row(main, () => Edit(done ? null : task), schedule, delete);
        AutomationProperties.SetName(row, T("Ubah: {0}", task.Title));
        row.MouseEnter += (_, _) => delete.Show(true);
        row.MouseLeave += (_, _) => delete.Show(false);
        return row;
    }
}
