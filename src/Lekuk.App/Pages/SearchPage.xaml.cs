using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Lekuk.App.Ui;

namespace Lekuk.App.Pages;

public partial class SearchPage : PageView
{
    private const int MaxResults = 7;
    private const double RowHeight = 44;

    private readonly DispatcherTimer _files = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private IReadOnlyList<SearchResult> _quick = [], _found = [], _shown = [];
    private string _query = "";
    private int _selected;

    public SearchPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Box.TextChanged += (_, _) => Search();
        Box.PreviewKeyDown += OnKey;
        _files.Tick += async (_, _) => { _files.Stop(); await FindFilesAsync(); };
    }

    public override Size PageSize => new(620, 50 + 4 + 46 + (_query.Length == 0 ? 48 : 8 + _shown.Count * RowHeight) + 14);

    protected override void OnShown() => _ = PrepareAsync();

    protected override void OnHidden()
    {
        _files.Stop();
        Box.Text = "";
    }

    public override void OnSelected() => App.FocusField(Box);

    public override bool OnEscape()
    {
        if (Box.Text.Length == 0) return false;
        Box.Text = "";
        return true;
    }

    public void Search(string text) => Box.Text = text;

    private async Task PrepareAsync()
    {
        await App.Search.PrepareAsync();
        if (IsShown && _query.Length > 0) Search();
    }

    private void Search()
    {
        _query = Box.Text.Trim();
        _quick = _query.Length == 0 ? [] : App.Search.Quick(_query);
        _files.Stop();
        if (_query.Length >= 2 && App.Settings.Current.SearchFiles) _files.Start();
        else _found = [];
        _selected = 0;
        Show();
    }

    private async Task FindFilesAsync()
    {
        string query = _query;
        var found = await App.Search.FilesAsync(query);
        if (query != _query) return; // sudah mengetik yang lain
        _found = found;
        Show();
    }

    private void Show()
    {
        Hint.Show(_query.Length == 0);
        SearchResult[] elsewhere = _query.Length == 0 ? [] : [.. App.Search.Elsewhere(_query)];
        _shown = _query.Length == 0 ? [] :
            [.. _quick.Concat(_found.Where(f => _quick.All(q => q.IconPath != f.IconPath))).OrderByDescending(r => r.Score).Take(MaxResults - elsewhere.Length), .. elsewhere];
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _shown.Count - 1));
        Results.Children.Clear();
        for (int i = 0; i < _shown.Count; i++) Results.Children.Add(Row(_shown[i], i == _selected));
        RequestResize();
    }

    private FrameworkElement Row(SearchResult result, bool selected)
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
        var title = new TextBlock { Text = result.Title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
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
        if (!result.StaysOpen) App.CloseNotch();
        result.Run();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        int step = e.Key switch { Key.Down => 1, Key.Up => -1, _ => 0 };
        if (step != 0 && _shown.Count > 0)
        {
            _selected = (_selected + step + _shown.Count) % _shown.Count;
            e.Handled = true;
            Show();
        }
        else if (e.Key == Key.Enter && _shown.Count > 0)
        {
            e.Handled = true;
            Run(_shown[_selected]);
        }
    }
}
