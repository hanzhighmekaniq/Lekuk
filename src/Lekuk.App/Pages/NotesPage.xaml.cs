using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.App.Widgets;
using Lekuk.Core.Daily;
using Lekuk.Core.Widgets;

namespace Lekuk.App.Pages;

public partial class NotesPage : PageView
{
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly Button _pin;
    private long _current;
    private bool _loading;

    public NotesPage(AppServices app) : base(app)
    {
        InitializeComponent();
        NewNote.Click += (_, _) => Create();
        FirstNote.Click += (_, _) => Create();
        Editor.TextChanged += (_, _) => { if (_loading) return; _save.Stop(); _save.Start(); };
        _save.Tick += (_, _) => Save();
        _pin = Make.IconButton("\uE718", "", TogglePin, true);
        Tools.Children.Add(Make.CopyButton(() => Editor.Text.Length > 0 && App.Shelf.Copy(Editor.Text)));
        Tools.Children.Add(_pin);
        Tools.Children.Add(Make.IconButton("\uE74D", T("Hapus catatan"), Remove, true));
        App.Notes.Changed += () => { if (IsShown) Build(); };
        App.Settings.Changed += () => { if (IsShown) ShowPin(); };
    }

    public override Size PageSize => App.Notes.Book.Items.Count == 0 ? new(560, 232) : new(660, 344);

    protected override void OnShown() => Build();

    protected override void OnHidden()
    {
        Save();
        RemoveBlank(0);
    }

    /// <summary>Membuka satu catatan, misalnya dari widget atau dock.</summary>
    public void Open(long id)
    {
        Save();
        _current = id;
        RemoveBlank(id);
        Build();
    }

    private void Create()
    {
        Save();
        // Catatan kosong yang sudah ada dipakai lagi daripada menumpuk.
        long id = App.Notes.Book.Items.FirstOrDefault(n => IsBlank(n) && !IsPinned(n.Id))?.Id ?? App.Notes.Change((b, now) => b.Add("", now));
        bool first = App.Notes.Book.Items.Count == 1;
        _current = id;
        Build();
        if (first) RequestResize();
        App.FocusField(Editor);
    }

    private void Remove()
    {
        _save.Stop();
        if (App.Notes.Book.Find(_current) is not { } note) return;
        note = note with { Text = Editor.Text };
        _current = 0;
        App.Notes.Change((b, _) => { b.Delete(note.Id); return true; });
        RequestResize();
        if (IsBlank(note)) return;
        Undo.Show(T("Dihapus: {0}", Short(note)), () =>
        {
            App.Notes.Change((b, _) => { b.Restore(note); return true; });
            Open(note.Id);
            RequestResize();
        });
    }

    private void Save()
    {
        if (!_save.IsEnabled) return;
        _save.Stop();
        App.Notes.Change((b, now) => b.Update(_current, Editor.Text, now));
    }

    // Catatan baru yang ditinggalkan tanpa isi tidak perlu disimpan.
    private void RemoveBlank(long except)
    {
        foreach (var note in App.Notes.Book.Items.Where(n => n.Id != except && IsBlank(n) && !IsPinned(n.Id)).ToList())
            App.Notes.Change((b, _) => { b.Delete(note.Id); return true; });
    }

    private void TogglePin()
    {
        Save();
        if (IsPinned(_current)) WidgetHost.RemoveNote(App, _current);
        else WidgetHost.Add(App, WidgetKind.Note, WidgetSize.Small, w => w with { Note = _current });
    }

    private bool IsPinned(long id) => App.Settings.Current is { WidgetsOn: true } s && s.Widgets.Any(w => w.Kind == WidgetKind.Note && w.Note == id);
    private static bool IsBlank(Note note) => string.IsNullOrWhiteSpace(note.Text);
    private static string Short(Note note) => note.Title.Length == 0 ? T("Catatan baru") : note.Title;

    private void Build()
    {
        var items = App.Notes.Book.Items;
        Body.Show(items.Count > 0);
        Empty.Show(items.Count == 0);
        if (items.Count == 0) return;
        if (App.Notes.Book.Find(_current) is null) _current = items[0].Id;

        var now = DateTime.Now;
        List.Children.Clear();
        foreach (var note in items)
        {
            var title = new TextBlock { Text = Short(note), FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis }.Own();
            if (note.Id == _current) title.FontWeight = FontWeights.SemiBold;
            var text = new StackPanel { Margin = new Thickness(0, 6, 0, 7) };
            text.Children.Add(title);
            text.Children.Add(Make.Text(When(note.Updated, now), "Dim", 12));
            var row = Make.Clickable(text, () => { if (_current != note.Id) Open(note.Id); }, "RowButton");
            row.Margin = new Thickness(0, 0, 6, 1);
            if (note.Id == _current) row.SetResourceReference(BackgroundProperty, "Soft");
            AutomationProperties.SetName(row, Short(note));
            List.Children.Add(row);
        }
        Load(App.Notes.Book.Find(_current)!, now);
    }

    private void Load(Note note, DateTime now)
    {
        Edited.Text = T("Diubah: {0}", When(note.Updated, now));
        if (!_save.IsEnabled && Editor.Text != note.Text)
        {
            _loading = true;
            Editor.Text = note.Text;
            _loading = false;
        }
        ShowPin();
    }

    private void ShowPin()
    {
        bool pinned = IsPinned(_current);
        string label = pinned ? T("Lepas dari desktop") : T("Tempel di desktop");
        _pin.Content = pinned ? "\uE77A" : "\uE718";
        _pin.ToolTip = label;
        AutomationProperties.SetName(_pin, label);
    }

    private static string When(DateTime at, DateTime now) => at.Date == now.Date ? TaskText.Clock(at) : TaskText.Day(at, now);
}
