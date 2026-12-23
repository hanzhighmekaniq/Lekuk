using System.Windows;
using System.Windows.Input;
using Lekuk.App.Ui;

namespace Lekuk.App.Pages;

public partial class SearchPage : PageView
{
    private readonly SearchList _results;

    public SearchPage(AppServices app) : base(app)
    {
        InitializeComponent();
        _results = new(app, 7) { Margin = new Thickness(0, 8, 0, 0), Chosen = r => { if (!r.StaysOpen) app.CloseNotch(); } };
        All.Children.Add(_results);
        _results.Changed += () => { Hint.Show(_results.Query.Length == 0); RequestResize(); };
        Box.TextChanged += (_, _) => _results.Search(Box.Text);
        Box.PreviewKeyDown += (_, e) => e.Handled = _results.OnKey(e.Key);
    }

    public override Size PageSize => new(620, 50 + 4 + 46 + (_results.Query.Length == 0 ? 48 : 8 + _results.Count * SearchList.RowHeight) + 14);

    protected override void OnShown() => _ = _results.PrepareAsync();

    protected override void OnHidden()
    {
        _results.Stop();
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
}
