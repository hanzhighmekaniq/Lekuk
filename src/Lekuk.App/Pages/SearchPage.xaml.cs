using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lekuk.App.Ui;
using Lekuk.Core;

namespace Lekuk.App.Pages;

public partial class SearchPage : PageView
{
    private readonly SearchList _results;
    private readonly double _width;
    private readonly Action<Control> _focus;

    /// <param name="leave">Menutup tempat halaman ini berada; bawaannya notch.</param>
    /// <param name="focus">Memberi fokus ke kolom ketiknya.</param>
    public SearchPage(AppServices app, double width = NotchRules.PanelWidth, Action? leave = null, Action<Control>? focus = null) : base(app)
    {
        (_width, _focus) = (width, focus ?? (box => App.FocusField(box)));
        leave ??= () => App.CloseNotch();
        InitializeComponent();
        _results = new(app, 7) { Margin = new Thickness(0, 8, 0, 0), Chosen = r => { if (!r.StaysOpen) leave(); } };
        All.Children.Add(_results);
        _results.Changed += () => { Hint.Show(_results.Query.Length == 0); RequestResize(); };
        Box.TextChanged += (_, _) => _results.Search(Box.Text);
        Box.PreviewKeyDown += (_, e) => e.Handled = _results.OnKey(e.Key);
    }

    protected override double PageWidth => _width;
    public override double PageHeight => 50 + 4 + 46 + (_results.Query.Length == 0 ? 48 : 8 + _results.Count * SearchList.RowHeight) + 14;

    protected override void OnShown() => _ = _results.PrepareAsync();

    protected override void OnHidden()
    {
        _results.Stop();
        Box.Text = "";
    }

    public override void OnSelected() => _focus(Box);

    public override bool OnEscape()
    {
        if (Box.Text.Length == 0) return false;
        Box.Text = "";
        return true;
    }

    public void Search(string text) => Box.Text = text;
}
