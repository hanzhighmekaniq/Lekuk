using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using Lekuk.App.Ui;
using Lekuk.Core.Daily;

namespace Lekuk.App.Pages;

public partial class TasksPage : PageView
{
    private TaskItem? _editing;
    private bool _stale = true;
    /// <summary>Baris yang sedang menutup; daftarnya baru disusun ulang sesudahnya.</summary>
    private int _closing;
    private DateTime _builtAt;

    public TasksPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Entry.Changed += ShowPreview;
        Entry.Submitted += Save;
        App.Tasks.Changed += () => { _stale = true; if (IsShown && _closing == 0) Build(); };
        ShowPreview();
    }

    public override double PageHeight => List.Children.Count == 0 ? 236 : Math.Clamp(50 + 6 + 42 + 26 + Tall(List) + 14, 200, 340);

    // Kelompoknya bergeser seiring waktu, misalnya dari hari ini menjadi terlambat.
    public override void Refresh() { if (_closing == 0 && (_stale || DateTime.Now - _builtAt > TimeSpan.FromSeconds(30))) Build(); }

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
        var read = Entry.Text.Trim().Length > 0 ? QuickText.Task(Entry.Text, now) : null;
        string schedule = read is null ? "" : TaskText.Schedule(read, now);
        if (read?.Repeat is { } repeat) schedule = $"{schedule} ({repeat.Text})";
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
        RequestResize();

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
        var title = new TextBlock { Text = task.Title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }.Own();
        var check = new CheckBox { IsChecked = done, Margin = new Thickness(-4, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        check.SetResourceReference(StyleProperty, "RoundCheck");
        AutomationProperties.SetName(check, done ? T("Tandai belum selesai: {0}", task.Title) : T("Selesaikan: {0}", task.Title));
        FrameworkElement? line = null;
        check.WhenToggled(_ => { if (done) App.Tasks.Change((b, t) => b.SetDone(task.Id, false, t)); else Complete(); });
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
        var side = new List<FrameworkElement> { schedule, delete };
        if (!done && task.Repeat is { } rule)
        {
            var stop = Make.IconButton("\uE8EE", T("{0}. Klik untuk berhenti mengulang", rule.Text), () =>
            {
                App.Tasks.Change((b, _) => b.StopRepeating(task.Id));
                Undo.Show(T("Tidak berulang lagi: {0}", task.Title), () => App.Tasks.Change((b, _) => { b.Delete(task.Id); b.Restore(task); }));
            }, true);
            stop.Margin = new Thickness(4, 0, -4, 0);
            side.Insert(1, stop);
        }
        var row = line = Make.Row(main, () => Edit(done ? null : task), [.. side]);
        AutomationProperties.SetName(row, T("Ubah: {0}", task.Title));
        row.MouseEnter += (_, _) => delete.Show(true);
        row.MouseLeave += (_, _) => delete.Show(false);
        return row;

        // Dicoret dulu supaya terlihat apa yang selesai, lalu barisnya menutup.
        void Complete()
        {
            _closing++;
            try { App.Tasks.Change((b, t) => b.SetDone(task.Id, true, t)); }
            catch { _closing--; throw; }
            if (!Motion.IsOn || line is not { ActualHeight: > 0 }) { Closed(); return; }
            title.TextDecorations = TextDecorations.Strikethrough;
            title.Tint("FgFaint");
            (line.IsHitTestVisible, line.ClipToBounds, line.MinHeight) = (false, true, 0);
            var wait = Motion.Time(320);
            line.Play(OpacityProperty, new DoubleAnimation(1, 0, Motion.Time(200)) { BeginTime = wait });
            var close = new DoubleAnimation(line.ActualHeight, 0, Motion.Time(240)) { BeginTime = wait, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
            close.Completed += (_, _) => Closed();
            line.Play(HeightProperty, close);
        }

        void Closed()
        {
            if (--_closing == 0 && IsShown) Build();
        }
    }
}
