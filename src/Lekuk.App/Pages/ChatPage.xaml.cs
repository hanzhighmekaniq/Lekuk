using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Lekuk.App.Ui;
using Lekuk.Core.Chat;
using Lekuk.Core.Shelf;

namespace Lekuk.App.Pages;

/// <summary>Tanya jawab dengan AI pilihan pengguna.</summary>
public partial class ChatPage : PageView
{
    private const int MaxModels = 40;

    private MarkdownView? _answer;
    private bool _stale = true, _follow = true, _choosing;

    private readonly Action<Control> _focus;

    public ChatPage(AppServices app, Action<Control>? focus = null) : base(app)
    {
        _focus = focus ?? (box => App.FocusField(box));
        InitializeComponent();
        Send.Click += (_, _) => { if (App.Chat.Talk.IsBusy) App.Chat.Stop(); else Submit(); };
        NewChat.Click += (_, _) => { App.Chat.Clear(); _focus(Box); };
        Picker.Click += (_, _) => Choose(!_choosing);
        EnterKey.Click += (_, _) => App.OpenSettings("Tanya AI");
        CreateKey.Click += (_, _) => Shell.Open(App.Chat.Provider.KeyPage);
        Box.PreviewKeyDown += OnKey;
        Box.TextChanged += (_, _) => UpdateSend();
        Box.SizeChanged += (_, _) => RequestResize();
        Filter.TextChanged += (_, _) => _ = ShowModelsAsync();
        Scroll.ScrollChanged += OnScroll;
        App.Chat.Changed += Invalidate;
        App.Chat.Grew += OnGrew;
        App.Shelf.History.Changed += () => { if (!HasTalk) Invalidate(); };
        foreach (string idea in new[] { "Buat ringkasan", "Jelaskan", "Perbaiki tulisannya", "Terjemahkan ke bahasa Inggris" })
        {
            var button = Make.Button(T(idea), () => UseClip(T(idea)));
            button.Margin = new Thickness(0, 0, 8, 6);
            Ideas.Children.Add(button);
        }
    }

    private bool HasTalk => App.Chat.Talk.Entries.Count > 0;

    public override double PageHeight => _choosing ? (Filter.Visibility == Visibility.Visible ? 424 : Math.Clamp(50 + 2 + 40 + Tall(Providers) + Math.Max(Tall(ModelList), Tall(ModelNote)) + 14, 208, 424))
        : HasTalk ? 430
        : !App.Chat.IsReady ? 218
        : 50 + 2 + 40 + (ClipPart.IsVisible ? 126 : 28) + 10 + Math.Max(45, Box.ActualHeight) + 14;

    protected override void OnShown() { App.Chat.IsWatched = true; _stale = true; }

    protected override void OnHidden()
    {
        App.Chat.IsWatched = false;
        _choosing = false;
    }

    public override void OnSelected() { if (App.Chat.IsReady) _focus(Box); }

    public override bool OnEscape()
    {
        if (_choosing) { Choose(false); return true; }
        if (!App.Chat.Talk.IsBusy) return false;
        App.Chat.Stop();
        return true;
    }

    public override void Refresh() { if (_stale) Build(); }

    private void Invalidate() { _stale = true; if (IsShown) Build(); }

    private void Submit()
    {
        if (string.IsNullOrWhiteSpace(Box.Text) || App.Chat.Talk.IsBusy) return;
        string text = Box.Text;
        _follow = true;
        Box.Text = "";
        App.Chat.Ask(text);
    }

    private void UseClip(string idea)
    {
        if (LastCopied() is not { } text) return;
        // Diperlihatkan dulu; baru terkirim saat pengguna menekan Enter.
        Box.Text = idea + ":\n\n" + text;
        _focus(Box);
        Box.CaretIndex = Box.Text.Length;
        Box.ScrollToEnd();
    }

    private string? LastCopied() => App.Settings.Current.ClipboardEnabled ? App.Shelf.History.Items.Where(i => i.Image is null).MaxBy(i => i.At)?.Text : null;

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
        e.Handled = true;
        Submit();
    }

    private void Build()
    {
        _stale = false;
        var chat = App.Chat;
        bool ready = chat.IsReady, talk = HasTalk;
        ModelName.Text = ready ? chat.Model.Name : chat.Provider.Name;
        AutomationProperties.SetName(Picker, T("Model: {0}", ModelName.Text));
        Arrow.Text = _choosing ? "\uE70E" : "\uE70D";
        NewChat.Show(talk && !_choosing);
        Models.Show(_choosing);
        Scroll.Show(talk && !_choosing);
        NoKey.Show(!ready && !talk && !_choosing);
        Start.Show(ready && !talk && !_choosing);
        Composer.Show(ready && !_choosing);
        NoKeyTitle.Text = T("Tanya AI butuh API key {0}", chat.Provider.Name);
        CreateKey.Content = T("Buka situs {0}", chat.Provider.Name);
        StartText.Text = T("Tanya apa saja. Obrolan ini hanya ada di memori dan hilang saat HanzDeck ditutup.");
        string? copied = LastCopied();
        ClipPart.Show(copied is not null);
        ClipText.Text = copied is null ? "" : ClipboardHistory.Preview(copied);
        UpdateSend();
        if (_choosing) { ShowProviders(); _ = FitModelsAsync(); }

        List.Children.Clear();
        _answer = null;
        foreach (var entry in chat.Talk.Entries) Add(entry);
        if (_follow) Scroll.ScrollToEnd();
        RequestResize();
    }

    private void UpdateSend()
    {
        bool busy = App.Chat.Talk.IsBusy;
        string label = busy ? T("Hentikan jawaban") : T("Kirim");
        Send.Content = busy ? "\uEE95" : "\uE724";
        Send.ToolTip = label;
        Send.IsEnabled = busy || !string.IsNullOrWhiteSpace(Box.Text);
        AutomationProperties.SetName(Send, label);
    }

    private void Add(ChatEntry entry)
    {
        var question = new TextBlock { FlowDirection = Direction.Of(entry.Question), Text = entry.Question, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, MaxHeight = 200, TextTrimming = TextTrimming.CharacterEllipsis };
        var bubble = new Border { Child = question, CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 8, 13, 9), MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Right };
        bubble.SetResourceReference(Border.BackgroundProperty, "Soft");
        bubble.Margin = new Thickness(0, List.Children.Count == 0 ? 0 : 16, 0, 12);
        List.Children.Add(bubble);

        if (entry.State == AnswerState.Waiting) { List.Children.Add(Waiting(entry)); return; }
        if (entry.Answer.Length > 0)
        {
            _answer = new MarkdownView(App.Shelf.Copy);
            _answer.Update(entry.Answer);
            List.Children.Add(_answer);
        }
        if (entry.State == AnswerState.Failed) List.Children.Add(Problem(entry));
        if (!entry.IsBusy && entry.Answer.Length > 0) List.Children.Add(Footer(entry));
    }

    private static TextBlock Waiting(ChatEntry entry)
    {
        var text = Make.Text(T("{0} sedang berpikir", entry.Model));
        if (!SystemParameters.ClientAreaAnimation) return text;
        var pulse = new DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(800)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(pulse, 20);
        text.BeginAnimation(OpacityProperty, pulse);
        return text;
    }

    private StackPanel Footer(ChatEntry entry)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-8, 4, 0, 0) };
        row.Children.Add(Make.CopyButton(() => App.Shelf.Copy(entry.Answer)));
        if (entry == App.Chat.Talk.Last && entry.State != AnswerState.Failed) row.Children.Add(Make.IconButton("\uE72C", T("Jawab ulang"), Again, true));
        var name = Make.Text(entry.State == AnswerState.Stopped ? T("{0}, dihentikan", entry.Model) : entry.Model, "Dim", 12);
        name.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(name);
        return row;
    }

    private StackPanel Problem(ChatEntry entry)
    {
        var provider = App.Chat.Provider;
        var panel = new StackPanel { Margin = new Thickness(0, entry.Answer.Length > 0 ? 10 : 0, 0, 0) };
        var line = new DockPanel();
        var icon = Make.Glyph("\uE7BA", 14);
        (icon.Foreground, icon.Margin, icon.VerticalAlignment) = (Theme.Orange, new Thickness(0, 3, 9, 0), VerticalAlignment.Top);
        line.Children.Add(icon);
        line.Children.Add(new TextBlock { Text = ChatText.Explain(entry.Error, provider.Name, entry.Model), FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(line);
        if (entry.Detail.Length > 0 && entry.Error is ChatError.Unknown or ChatError.Forbidden)
            panel.Children.Add(new TextBlock { Text = entry.Detail, FontSize = 12, Margin = new Thickness(23, 3, 0, 0), TextWrapping = TextWrapping.Wrap, MaxHeight = 64, Foreground = Make.Resource("FgDim") });
        if (entry != App.Chat.Talk.Last) return panel;

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(23, 9, 0, 0) };
        (string Label, Action Run)? fix = entry.Error switch
        {
            ChatError.BadKey => (T("Ganti API key"), () => App.OpenSettings("Tanya AI")),
            ChatError.NoCredit => (T("Buka situs {0}", provider.Name), () => { Shell.Open(provider.BillingPage); }),
            ChatError.ModelNotFound or ChatError.Forbidden => (T("Pilih model"), () => Choose(true)),
            ChatError.TooLong => (T("Obrolan baru"), App.Chat.Clear),
            _ => null,
        };
        if (fix is { } f) actions.Children.Add(Make.Button(f.Label, f.Run));
        if (entry.Error != ChatError.CutOff)
        {
            var retry = Make.Button(T("Coba lagi"), Again);
            retry.Margin = new Thickness(actions.Children.Count > 0 ? 8 : 0, 0, 0, 0);
            actions.Children.Add(retry);
        }
        if (actions.Children.Count > 0) panel.Children.Add(actions);
        return panel;
    }

    private void Again()
    {
        _follow = true;
        App.Chat.Retry();
    }

    private void OnGrew()
    {
        if (!IsShown || _stale) { _stale = true; return; }
        if (_answer is null || App.Chat.Talk.Last is not { State: AnswerState.Writing } last) { Build(); return; }
        if (List.Children[^1] != _answer) { Build(); return; } // potongan pertama menggantikan tanda menunggu
        _answer.Update(last.Answer);
    }

    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        // Ikuti jawaban yang bertambah, kecuali pengguna sedang menggulir ke atas.
        if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0) _follow = Scroll.VerticalOffset >= Scroll.ScrollableHeight - 12;
        else if (_follow) Scroll.ScrollToEnd();
    }

    /// <summary>Membuka atau menutup pilihan penyedia dan model.</summary>
    public void Choose(bool open)
    {
        _choosing = open;
        Filter.Text = "";
        Build();
        if (!open && App.Chat.IsReady) _focus(Box);
    }

    private void ShowProviders()
    {
        Providers.Children.Clear();
        foreach (var provider in ProviderInfo.All)
            Providers.Children.Add(Make.Chip(provider.Name, provider == App.Chat.Provider, () =>
            {
                if (provider == App.Chat.Provider) return;
                Filter.Text = "";
                App.Chat.Use(provider.Id);
            }));
    }

    /// <summary>Notch mengikuti panjang daftar modelnya, juga setelah daftarnya selesai diambil.</summary>
    private async Task FitModelsAsync()
    {
        var showing = ShowModelsAsync();
        RequestResize();
        await showing;
        if (_choosing) RequestResize();
    }

    private async Task ShowModelsAsync()
    {
        if (!_choosing) return;
        var provider = App.Chat.Provider;
        ModelList.Children.Clear();
        if (!App.Chat.IsReady)
        {
            Filter.Show(false);
            ModelNote.Show(false);
            ModelList.Children.Add(new TextBlock { Text = T("Belum ada API key untuk {0}.", provider.Name), FontSize = 14, Margin = new Thickness(2, 6, 0, 12) });
            var add = Make.Button(T("Masukkan API key"), () => App.OpenSettings("Tanya AI"), true);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            ModelList.Children.Add(add);
            return;
        }
        ModelNote.Show(true);
        ModelNote.Text = T("Mengambil daftar model.");
        IReadOnlyList<ChatModel> models;
        try { models = await App.Chat.ModelsAsync(provider.Id); }
        catch (ChatException ex)
        {
            if (provider == App.Chat.Provider && _choosing) ModelNote.Text = ChatText.Explain(ex.Error, provider.Name, "");
            return;
        }
        if (provider != App.Chat.Provider || !_choosing) return;

        var current = App.Chat.Model;
        if (models.All(m => m.Id != current.Id)) models = [current, .. models];
        else models = [.. models.OrderByDescending(m => m.Id == current.Id)];
        Filter.Show(models.Count > 12);
        string find = Filter.Text.Trim();
        var found = models.Where(m => find.Length == 0 || m.Name.Contains(find, StringComparison.CurrentCultureIgnoreCase) || m.Id.Contains(find, StringComparison.OrdinalIgnoreCase)).ToList();
        ModelNote.Show(found.Count == 0);
        ModelNote.Text = T("Tidak ada model dengan nama itu.");
        ModelList.Children.Clear();
        foreach (var model in found.Take(MaxModels))
        {
            var name = new TextBlock { Text = model.Name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var side = Make.Text(model.Id == model.Name ? "" : model.Id, "Dim", 12);
            (side.MaxWidth, side.Margin) = (240, new Thickness(12, 0, 0, 0));
            var tick = Make.Glyph("\uE73E", 13);
            (tick.Margin, tick.Opacity) = (new Thickness(12, 0, 2, 0), model.Id == current.Id ? 1 : 0);
            tick.Tint("Accent");
            var row = Make.Row(name, () => { App.Chat.Use(model); Choose(false); }, side, tick);
            AutomationProperties.SetName(row, model.Name);
            ModelList.Children.Add(row);
        }
        if (found.Count > MaxModels) ModelList.Children.Add(new TextBlock { Text = T("{0} model lain. Ketik untuk mencari.", found.Count - MaxModels), FontSize = 12, Margin = new Thickness(10, 8, 0, 4), Foreground = Make.Resource("FgDim") });
    }
}
