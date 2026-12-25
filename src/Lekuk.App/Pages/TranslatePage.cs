using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Chat;

namespace Lekuk.App.Pages;

/// <summary>Terjemahan berdampingan: teks di kiri, hasilnya mengalir di kanan. Bahasa asalnya dikenali sendiri.</summary>
public sealed class TranslatePage : PageView
{
    private readonly TextBox _box = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = Translation.Longest, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12, 10, 12, 10), VerticalContentAlignment = VerticalAlignment.Top,
    };
    private readonly TextBlock _from = Make.Text("", "Dim", 13), _count = Make.Text("", "Dim", 12), _result = new() { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21 }, _hint = Make.Text("", "Dim", 13);
    private readonly Button _to, _swap, _copy;
    private readonly WrapPanel _languages = new();
    private readonly ScrollViewer _answer, _choices;
    private readonly DockPanel _all = new() { Margin = new Thickness(24, 2, 24, 14) };
    private readonly StackPanel _noKey = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 26, 16) };
    private readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private CancellationTokenSource? _running;
    private Translation _shown = new(null, null, "");
    private string _done = "";

    public TranslatePage(AppServices app) : base(app)
    {
        _box.Tag = T("Ketik atau tempel teks");
        AutomationProperties.SetName(_box, T("Teks yang diterjemahkan"));
        _to = Make.Clickable(new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold }, () => Choose(_choices!.Visibility != Visibility.Visible));
        (_to.Padding, _to.HorizontalAlignment) = (new Thickness(9, 5, 9, 5), HorizontalAlignment.Left);
        _swap = Make.IconButton("\uE8AB", T("Tukar bahasa"), Swap);
        _copy = Make.CopyButton(() => _shown.Text.Length > 0 && App.Shelf.Copy(_shown.Text));
        _answer = new() { Content = _result, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(13, 11, 8, 10), Focusable = false };
        _choices = new() { Content = _languages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 8, 4, 4), Visibility = Visibility.Collapsed, Focusable = false };

        var top = Columns(34);
        _from.Margin = new Thickness(4, 0, 0, 0);
        Put(top, _from, 0);
        Put(top, _swap, 1);
        Put(top, _to, 2);
        DockPanel.SetDock(top, Dock.Top);
        var foot = Columns(26);
        foot.Margin = new Thickness(0, 6, 0, 0);
        var start = new DockPanel();
        var scan = Make.IconButton("\uE8D2", T("Ambil teks dari layar"), () => { App.CloseNotch(); _ = App.Capture.TextAsync(text => App.Translate(text)); }, true);
        DockPanel.SetDock(scan, Dock.Right);
        start.Children.Add(scan);
        start.Children.Add(_count);
        _count.Margin = new Thickness(4, 0, 0, 0);
        Put(foot, start, 0);
        var side = new DockPanel();
        DockPanel.SetDock(_copy, Dock.Right);
        side.Children.Add(_copy);
        side.Children.Add(_hint);
        _hint.Margin = new Thickness(4, 0, 0, 0);
        Put(foot, side, 2);
        DockPanel.SetDock(foot, Dock.Bottom);
        var middle = Columns(double.NaN);
        Put(middle, _box, 0);
        var sheet = new Border { CornerRadius = new CornerRadius(14), Child = new Grid { Children = { _answer, _choices } } };
        sheet.SetResourceReference(Border.BackgroundProperty, "Faint");
        Put(middle, sheet, 2);
        _all.Children.Add(top);
        _all.Children.Add(foot);
        _all.Children.Add(middle);

        _noKey.Children.Add(Make.Text(T("Terjemahan memakai AI pilihan Anda"), "Strong", 15));
        var why = Make.Text(T("Masukkan API key di Tanya AI sekali saja. Gemini menyediakan kunci gratis."), "Dim");
        (why.TextWrapping, why.Margin) = (TextWrapping.Wrap, new Thickness(0, 5, 0, 14));
        _noKey.Children.Add(why);
        var key = Make.Button(T("Masukkan API key"), () => App.OpenSettings("Tanya AI"), true);
        key.HorizontalAlignment = HorizontalAlignment.Left;
        _noKey.Children.Add(key);
        Content = new Grid { Children = { _all, _noKey } };

        _box.TextChanged += (_, _) => { _pause.Stop(); if (!string.IsNullOrWhiteSpace(_box.Text)) _pause.Start(); else Clear(); ShowCount(); };
        _box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
            e.Handled = true;
            _ = TranslateAsync();
        };
        _pause.Tick += (_, _) => { _pause.Stop(); if (App.Settings.Current.TranslateLive) _ = TranslateAsync(); };
        App.Chat.Changed += () => { if (IsShown) Refresh(); };
    }

    public override Size PageSize => App.Chat.IsReady ? new(700, 316) : new(560, 208);
    public override void OnSelected() { if (App.Chat.IsReady) App.FocusField(_box); }
    protected override void OnShown() { Refresh(); RequestResize(); }

    protected override void OnHidden()
    {
        _pause.Stop();
        Choose(false);
    }

    public override bool OnEscape()
    {
        if (_choices.Visibility == Visibility.Visible) { Choose(false); return true; }
        if (_running is not { IsCancellationRequested: false }) return false;
        _running.Cancel();
        ShowHint();
        return true;
    }

    public override void Refresh()
    {
        bool ready = App.Chat.IsReady;
        if (ready != (_all.Visibility == Visibility.Visible) || _noKey.Visibility == _all.Visibility) RequestResize();
        _all.Show(ready);
        _noKey.Show(!ready);
        ((TextBlock)_to.Content).Text = Called(_shown.To ?? Target) + "  ▾";
        AutomationProperties.SetName(_to, T("Terjemahkan ke {0}", Called(Target)));
        _from.Text = _shown.From is { } from ? T("{0}, dikenali otomatis", Called(from)) : T("Deteksi bahasa otomatis");
        ShowCount();
        ShowHint();
    }

    /// <summary>Menerjemahkan teks dari tempat lain, misalnya hasil baca layar.</summary>
    public void Use(string text)
    {
        _box.Text = text.Length > Translation.Longest ? text[..Translation.Longest] : text;
        _ = TranslateAsync();
    }

    internal void Set(string text, Translation result)
    {
        _box.Text = text;
        _pause.Stop();
        (_shown, _done) = (result, text);
        _result.Text = result.Text;
        Refresh();
    }

    private string Target => App.Settings.Current.TranslateTo is { Length: > 0 } code ? code : Culture.TwoLetterISOLanguageName;
    private string Other => Target == "en" ? (Culture.TwoLetterISOLanguageName is "en" ? "id" : Culture.TwoLetterISOLanguageName) : "en";
    private static string Called(string code) => Translation.Name(code, Culture);

    private async Task TranslateAsync()
    {
        _pause.Stop();
        string text = _box.Text.Trim(), target = Target;
        if (text.Length == 0 || !App.Chat.IsReady || _done == target + text) return;
        _done = target + text;
        _running?.Cancel();
        using var running = _running = new CancellationTokenSource();
        Choose(false);
        ShowHint();
        string? problem;
        try { problem = await App.Chat.CompleteAsync(Translation.Prompt(target, Other), text, Show, running.Token); }
        catch (OperationCanceledException) { return; }
        finally { if (_running == running) _running = null; }
        if (problem is not null) { _done = ""; _result.Text = problem; _shown = new(null, null, ""); }
        Refresh();
    }

    private void Show(string answer)
    {
        _shown = Translation.Read(answer);
        _result.Text = _shown.Text;
        _result.FlowDirection = Direction.Of(_shown.Text);
        Refresh();
    }

    private void Clear()
    {
        _running?.Cancel();
        (_shown, _done, _result.Text) = (new(null, null, ""), "", "");
        Refresh();
    }

    // Terjemahannya menjadi teks baru, dan bahasa asalnya menjadi tujuan.
    private void Swap()
    {
        if (_shown is not { From: { } from, Text.Length: > 0 } old) return;
        App.Settings.Update(s => s.TranslateTo = from);
        _shown = new(null, null, "");
        _box.Text = old.Text;
        _ = TranslateAsync();
    }

    private void Choose(bool show)
    {
        _choices.Show(show);
        _answer.Show(!show);
        if (!show) return;
        _languages.Children.Clear();
        foreach (string code in Translation.Languages)
        {
            var chip = Make.Chip(Called(code), code == Target, () =>
            {
                App.Settings.Update(s => s.TranslateTo = code);
                _shown = _shown with { To = null };
                Choose(false);
                Refresh();
                _ = TranslateAsync();
            });
            chip.Margin = new Thickness(0, 0, 4, 4);
            _languages.Children.Add(chip);
        }
    }

    private void ShowCount()
    {
        _count.Text = L.Fixed($"{_box.Text.Length} / {Translation.Longest}");
        _swap.IsEnabled = _shown is { From: not null, Text.Length: > 0 };
        _copy.IsEnabled = _shown.Text.Length > 0;
    }

    private void ShowHint() => _hint.Text = _running is { IsCancellationRequested: false } ? T("Menerjemahkan…") : _shown.Text.Length > 0 ? App.Chat.Model.Name : T("Enter untuk menerjemahkan");

    private static Grid Columns(double height)
    {
        var grid = new Grid { Height = height };
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new());
        return grid;
    }

    private static void Put(Grid grid, UIElement part, int column)
    {
        Grid.SetColumn(part, column);
        grid.Children.Add(part);
    }
}
