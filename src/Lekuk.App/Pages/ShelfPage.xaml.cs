using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Shelf;
using Microsoft.Win32;

namespace Lekuk.App.Pages;

public partial class ShelfPage : PageView
{
    private const int Visible = 40; // cukup untuk dipindai; sisanya lewat pencarian
    private bool _stale = true;

    public ShelfPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Search.TextChanged += (_, _) => Build();
        ClearText.Click += (_, _) => App.Shelf.History.Clear();
        ClearFiles.Click += (_, _) => App.Shelf.ClearFiles();
        PasteFile.Click += (_, _) => App.Shelf.AddFromClipboard();
        AddFile.Click += (_, _) => ShowAdding(Adding.Visibility != Visibility.Visible);
        PickFile.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Multiselect = true, Title = T("Pilih berkas untuk rak") };
            if (dialog.ShowDialog() == true) Take(dialog.FileNames);
        };
        PickFolder.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Multiselect = true, Title = T("Pilih folder untuk rak") };
            if (dialog.ShowDialog() == true) Take(dialog.FolderNames);
        };
        Address.TextChanged += (_, _) => Missing.Show(false);
        Address.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || Address.Text.Trim().Length == 0) return;
            e.Handled = true;
            if (FileShelf.Resolve(Address.Text) is { } path) { Take([path]); return; }
            Missing.Text = T("Alamat ini tidak ditemukan.");
            Missing.Show(true);
        };
        App.Shelf.Changed += () => { _stale = true; if (IsShown) Build(); };
        App.Settings.Changed += () => _stale = true;
    }

    public override Size PageSize => new(App.Settings.Current.ShelfStyle == ShelfStyle.Bento ? 660 : 560, 320);

    public override void Refresh() { if (_stale) Build(); }
    protected override void OnHidden() => ShowAdding(false);

    public override bool OnEscape()
    {
        if (Adding.Visibility != Visibility.Visible) return false;
        ShowAdding(false);
        return true;
    }

    private void ShowAdding(bool show)
    {
        Adding.Show(show);
        Missing.Show(false);
        Address.Clear();
        if (show) App.FocusField(Address);
    }

    private void Take(string[] paths)
    {
        App.Shelf.AddFiles(paths);
        ShowAdding(false);
    }

    private void Build()
    {
        _stale = false;
        var settings = App.Settings.Current;
        bool bento = settings.ShelfStyle == ShelfStyle.Bento;
        FileColumn.Width = new GridLength(bento ? 0.85 : 0.6, GridUnitType.Star);

        var items = App.Shelf.History.Find(Search.Text).Take(Visible).ToList();
        Texts.Children.Clear();
        foreach (var item in items) Texts.Children.Add(ClipRow.Create(App, item));
        TextEmpty.Show(items.Count == 0);
        TextEmpty.Text = !settings.ClipboardEnabled ? T("Riwayat teks dimatikan di Pengaturan.")
            : Search.Text.Length > 0 ? T("Tidak ada teks yang cocok.") : T("Teks yang Anda salin akan muncul di sini.");
        ClearText.IsEnabled = App.Shelf.History.Items.Any(i => !i.IsPinned);

        Files.Children.Clear();
        foreach (string path in App.Shelf.Files.Paths) Files.Children.Add(bento ? FileTile(path) : FileRow(path));
        FileEmpty.Show(App.Shelf.Files.Paths.Count == 0 && Adding.Visibility != Visibility.Visible);
        ClearFiles.IsEnabled = App.Shelf.Files.Paths.Count > 0;
    }

    private FrameworkElement FileTile(string path)
    {
        var icon = new Image { Width = 40, Height = 40, Margin = new Thickness(0, 9, 0, 6) };
        Make.LoadIcon(icon, path, 80);
        var name = new TextBlock { Text = FileShelf.DisplayName(path), FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 31, Margin = new Thickness(4, 0, 4, 6) };
        var stack = new StackPanel();
        stack.Children.Add(icon);
        stack.Children.Add(name);
        var remove = Make.IconButton("\uE711", T("Lepas dari rak"), () => App.Shelf.RemoveFile(path), true);
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        remove.Visibility = Visibility.Collapsed;
        var look = Make.IconButton("\uE890", T("Lihat"), () => App.Preview.Show(path), true);
        (look.HorizontalAlignment, look.VerticalAlignment, look.Visibility) = (HorizontalAlignment.Left, VerticalAlignment.Top, Visibility.Collapsed);
        var grid = new Grid();
        grid.Children.Add(stack);
        grid.Children.Add(look);
        grid.Children.Add(remove);
        var tile = Make.Clickable(grid, () => Shell.Open(path));
        (tile.Width, tile.MinHeight, tile.Padding, tile.Margin) = (84, 96, new Thickness(0), new Thickness(0, 0, 4, 4));
        tile.MouseEnter += (_, _) => look.Visibility = remove.Visibility = Visibility.Visible;
        tile.MouseLeave += (_, _) => look.Visibility = remove.Visibility = Visibility.Collapsed;
        MakeFile(tile, path);
        return tile;
    }

    private FrameworkElement FileRow(string path)
    {
        var icon = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        Make.LoadIcon(icon, path, 40);
        var name = new TextBlock { Text = FileShelf.DisplayName(path), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var main = new DockPanel();
        main.Children.Add(icon);
        main.Children.Add(name);
        var remove = Make.IconButton("\uE711", T("Lepas dari rak"), () => App.Shelf.RemoveFile(path), true);
        remove.Visibility = Visibility.Hidden;
        var look = Make.IconButton("\uE890", T("Lihat"), () => App.Preview.Show(path), true);
        look.Visibility = Visibility.Hidden;
        var row = Make.Row(main, () => Shell.Open(path), look, remove);
        row.Width = 176;
        row.MouseEnter += (_, _) => look.Visibility = remove.Visibility = Visibility.Visible;
        row.MouseLeave += (_, _) => look.Visibility = remove.Visibility = Visibility.Hidden;
        MakeFile(row, path);
        return row;
    }

    // Klik membuka, seret memindahkan referensinya ke aplikasi lain.
    private static void MakeFile(FrameworkElement element, string path)
    {
        element.ToolTip = path;
        AutomationProperties.SetName(element, FileShelf.DisplayName(path));
        Point? start = null;
        element.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(element);
        element.PreviewMouseMove += (_, e) =>
        {
            if (start is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
            var moved = e.GetPosition(element) - from;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            if (Path.Exists(path)) DragDrop.DoDragDrop(element, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy | DragDropEffects.Link);
        };
    }
}
