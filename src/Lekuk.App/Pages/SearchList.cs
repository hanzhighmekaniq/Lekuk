using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Search;

namespace Lekuk.App.Pages;

/// <summary>Hasil pencarian yang dipilih dengan panah dan Enter; dipakai di notch dan di Menu Mulai.</summary>
public sealed class SearchList : StackPanel
{
    public const double RowHeight = 44;

    private readonly AppServices _app;
    private readonly int _most;
    private readonly DispatcherTimer _files = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private IReadOnlyList<SearchResult> _quick = [], _found = [], _shown = [];
    private int _selected;

    public SearchList(AppServices app, int most)
    {
        (_app, _most) = (app, most);
        // Kurs yang baru tiba langsung menggantikan baris yang menunggunya.
        app.Rates.Changed += () => { if (Query.Length > 0 && IsVisible) Search(Query); };
        _files.Tick += async (_, _) => { _files.Stop(); await FindFilesAsync(); };
    }

    public string Query { get; private set; } = "";
    public int Count => _shown.Count;
    /// <summary>Jumlah barisnya mungkin berubah.</summary>
    public event Action? Changed;
    /// <summary>Dipanggil sebelum hasilnya dijalankan.</summary>
    public Action<SearchResult> Chosen { get; set; } = _ => { };

    public async Task PrepareAsync()
    {
        await _app.Search.PrepareAsync();
        if (Query.Length > 0) Search(Query);
    }

    public void Search(string text)
    {
        Query = text.Trim();
        _quick = Query.Length == 0 ? [] : _app.Search.Quick(Query);
        _files.Stop();
        // Berkas dari ketikan sebelumnya hanya dipertahankan bila masih cocok, supaya Enter tidak membuka yang salah.
        bool files = Query.Length >= 2 && _app.Settings.Current.SearchFiles;
        _found = files ? [.. _found.Where(f => SearchRank.Score(f.Title, Query) > 0)] : [];
        if (files) _files.Start();
        _selected = 0;
        Show();
    }

    public void Stop() => _files.Stop();

    private async Task FindFilesAsync()
    {
        string query = Query;
        var found = await _app.Search.FilesAsync(query);
        if (query != Query) return; // sudah mengetik yang lain
        // Yang sedang disorot tetap disorot walau berkas yang baru datang naik di atasnya, supaya Enter membuka yang dilihat.
        var chosen = _shown.Count > 0 ? _shown[_selected] : null;
        _found = found;
        Show(chosen);
    }

    private void Show(SearchResult? keep = null)
    {
        SearchResult[] elsewhere = Query.Length == 0 ? [] : [.. _app.Search.Elsewhere(Query)];
        _shown = Query.Length == 0 ? [] :
            [.. _quick.Concat(_found.Where(f => _quick.All(q => q.IconPath != f.IconPath))).OrderByDescending(r => r.Score).Take(_most - elsewhere.Length), .. elsewhere];
        if (keep is not null) _selected = _shown.ToList().FindIndex(r => ReferenceEquals(r, keep) || r.IconPath is not null && (r.IconPath, r.Title, r.Detail) == (keep.IconPath, keep.Title, keep.Detail));
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _shown.Count - 1));
        Children.Clear();
        for (int i = 0; i < _shown.Count; i++) Children.Add(Row(_shown[i], i == _selected));
        Changed?.Invoke();
    }

    private Button Row(SearchResult result, bool selected)
    {
        FrameworkElement icon;
        if (result.IconPath is { } path)
        {
            var image = new Image { Width = 24, Height = 24 };
            Make.LoadIcon(image, path, 48);
            icon = image;
        }
        else icon = Make.Glyph(result.Glyph, 17);
        icon.Width = 24;
        icon.Margin = new Thickness(4, 0, 14, 0);
        var title = new TextBlock { Text = result.Title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis }.Own();
        var detail = Make.Text(result.Detail, "Dim", 12);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(title);
        text.Children.Add(detail);
        var main = new DockPanel();
        main.Children.Add(icon);
        main.Children.Add(text);
        FrameworkElement[] side = selected ? [Make.Text("Enter", "Dim", 12)] : [];
        var row = (Button)Make.Row(main, () => Run(result), side);
        row.Height = RowHeight;
        if (selected) row.SetResourceReference(BackgroundProperty, "Soft");
        AutomationProperties.SetName(row, $"{result.Title}, {result.Detail}");
        return row;
    }

    private void Run(SearchResult result)
    {
        Chosen(result);
        result.Run();
    }

    /// <returns>Benar bila tombolnya dipakai untuk memilih atau menjalankan hasil.</returns>
    public bool OnKey(Key key)
    {
        int step = key switch { Key.Down => 1, Key.Up => -1, _ => 0 };
        if (_shown.Count == 0 || step == 0 && key != Key.Enter) return false;
        if (step == 0) { Run(_shown[_selected]); return true; }
        _selected = (_selected + step + _shown.Count) % _shown.Count;
        Show();
        // Fokusnya tetap di kolom ketik, jadi pembaca layar diberi tahu mana yang terpilih.
        if (Children[_selected] is Button row && Keyboard.FocusedElement is UIElement field)
            System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(field)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
                AutomationNotificationProcessing.ImportantMostRecent, AutomationProperties.GetName(row), "lekuk-pilihan");
        return true;
    }
}
