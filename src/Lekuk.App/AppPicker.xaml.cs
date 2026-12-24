using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

/// <summary>Memilih aplikasi terpasang, berkas, folder, atau alamat web sebagai pintasan.</summary>
public partial class AppPicker : Window
{
    private sealed class Entry(string name, string target) : INotifyPropertyChanged
    {
        private ImageSource? _icon;
        private bool _asked;
        public string Name { get; } = name;
        public string Target { get; } = target;
        public event PropertyChangedEventHandler? PropertyChanged;

        // Hanya baris yang terlihat yang memuat ikonnya.
        public ImageSource? Icon
        {
            get
            {
                if (!_asked) { _asked = true; Load(); }
                return _icon;
            }
        }

        private async void Load()
        {
            _icon = await IconLoader.GetAsync(Target, 48);
            PropertyChanged?.Invoke(this, new(nameof(Icon)));
        }

        public override string ToString() => Name;
    }

    private List<Entry> _all = [];
    private ShortcutItem? _result;

    private AppPicker(AppsService apps)
    {
        ThemeMode = ThemeMode.System;
        InitializeComponent();
        this.Reads();
        Search.TextChanged += (_, _) => Filter();
        List.MouseDoubleClick += (_, _) => Accept();
        AddButton.Click += (_, _) => Accept();
        FileButton.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = T("Pilih berkas"), DereferenceLinks = false };
            if (dialog.ShowDialog(this) == true) Finish(new(Path.GetFileNameWithoutExtension(dialog.FileName), dialog.FileName));
        };
        FolderButton.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = T("Pilih folder") };
            if (dialog.ShowDialog(this) == true) Finish(new(Core.Shelf.FileShelf.DisplayName(dialog.FolderName), dialog.FolderName));
        };
        Loaded += async (_, _) =>
        {
            Search.Focus();
            _all = [.. (await apps.GetAsync()).Select(a => new Entry(a.Name, a.Target))];
            Filter();
        };
    }

    public static ShortcutItem? Pick(AppServices app, Window? owner)
    {
        var picker = new AppPicker(app.Apps) { Owner = owner };
        if (owner is null) picker.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        picker.ShowDialog();
        return picker._result;
    }

    private void Filter()
    {
        string query = Search.Text.Trim();
        var items = _all.Where(a => query.Length == 0 || a.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        string web = query.Contains("://") ? query : "https://" + query;
        if (query.Contains('.') && !query.Contains(' ') && AppSettings.IsWebUrl(web)) items.Insert(0, new(T("Buka alamat {0}", web), web));
        List.ItemsSource = items;
        if (items.Count > 0) List.SelectedIndex = 0;
        Status.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_all.Count > 0) Status.Text = T("Tidak ada aplikasi yang cocok.");
        AddButton.IsEnabled = items.Count > 0;
    }

    private void Accept()
    {
        if (List.SelectedItem is not Entry entry) return;
        bool web = AppSettings.IsWebUrl(entry.Target);
        Finish(new(web ? new Uri(entry.Target).Host : entry.Name, entry.Target, web ? "\uE774" : null));
    }

    private void Finish(ShortcutItem item)
    {
        _result = item;
        Close();
    }
}
