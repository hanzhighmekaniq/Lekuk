using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core.Daily;
using Microsoft.Win32;

namespace Lekuk.App.Pages;

public partial class MoneyPage : PageView
{
    private const int MaxBars = 5;
    private DateTime _month = DateTime.Today;
    private bool _stale = true;

    public MoneyPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Direction.Turn(Before, After);
        Before.Click += (_, _) => { _month = _month.AddMonths(-1); Build(); };
        After.Click += (_, _) => { _month = _month.AddMonths(1); Build(); };
        Export.Click += (_, _) => Save();
        Entry.Changed += ShowPreview;
        Entry.Submitted += () =>
        {
            if (QuickText.Money(Entry.Text) is not { } money) return;
            Entry.Text = "";
            _month = DateTime.Today;
            App.Money.Change(b => b.Add(money, DateTime.Now));
        };
        App.Money.Changed += () => { _stale = true; if (IsShown) Build(); };
        App.Settings.Changed += () => _stale = true;
    }

    private string Currency => App.Settings.Current.Currency;
    public override Size PageSize => new(680, 358);
    public override void Refresh() { if (_stale) Build(); }

    private void ShowPreview()
    {
        var money = QuickText.Money(Entry.Text);
        Preview.Text = Entry.Text.Trim().Length == 0 ? "" : money is null ? T("Sertakan jumlahnya, misalnya 25rb")
            : T(money.Amount > 0 ? "Masuk {0}, kategori {1}" : "Keluar {0}, kategori {1}", MoneyBook.Format(Math.Abs(money.Amount), Currency), T(money.Category));
        Preview.Tint(money is null ? "FgDim" : "Fg");
    }

    private void Build()
    {
        _stale = false;
        var month = App.Money.Book.Month(_month);
        MonthName.Text = Capital(Date(_month, "MMMM yyyy"));
        After.IsEnabled = new DateTime(_month.Year, _month.Month, 1) < new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Totals.Children.Clear();
        foreach (var (label, value) in new[] { (T("Masuk"), month.In), (T("Keluar"), month.Out), (T("Selisih"), month.Balance) })
        {
            var tile = new StackPanel { Margin = new Thickness(26, 0, 0, 0) };
            tile.Children.Add(Make.Text(label, "Dim", 12.5));
            tile.Children.Add(new TextBlock { Text = MoneyBook.Format(value, Currency), FontSize = 16, FontWeight = FontWeights.SemiBold });
            Totals.Children.Add(tile);
        }

        List.Children.Clear();
        foreach (var entry in month.Entries.Take(100)) List.Children.Add(Row(entry));
        Empty.Show(month.Entries.Count == 0);

        var spending = month.Spending;
        var shown = spending.Count > MaxBars ? [.. spending.Take(MaxBars - 1), (T("Gabungan lain"), spending.Skip(MaxBars - 1).Sum(x => x.Amount))] : spending;
        Chart.Child = shown.Count == 0 ? null : Charts.Bars(
            [.. shown.Select(x => new Column(T(x.Category), (double)x.Amount, $"{T(x.Category)}: {MoneyBook.Format(x.Amount, Currency)}, {x.Amount / month.Out:P0}"))],
            [.. shown.Select(x => MoneyBook.Short(x.Amount))], 232);
    }

    private FrameworkElement Row(MoneyEntry entry)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
        text.Children.Add(new TextBlock { Text = entry.Note.Length > 0 ? entry.Note : T(entry.Category), FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(Make.Text($"{T(entry.Category)}, {TaskText.DayInline(entry.At, DateTime.Now)}", "Dim", 12));
        var amount = new TextBlock { Text = (entry.Amount > 0 ? "+" : "") + MoneyBook.Format(entry.Amount, Currency), FontSize = 14, FontWeight = entry.Amount > 0 ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var delete = Make.IconButton("\uE74D", T("Hapus transaksi"), () =>
        {
            App.Money.Change(b => b.Delete(entry.Id));
            Undo.Show(T("Dihapus: {0}", entry.Note.Length > 0 ? entry.Note : T(entry.Category)), () => App.Money.Change(b => b.Restore(entry)));
        }, true);
        delete.Margin = new Thickness(6, 0, -6, 0);
        delete.Show(false);
        var row = Make.Row(text, null, amount, delete);
        row.MouseEnter += (_, _) => delete.Show(true);
        row.MouseLeave += (_, _) => delete.Show(false);
        return row;
    }

    private void Save()
    {
        var dialog = new SaveFileDialog { FileName = T("Keuangan Lekuk") + ".csv", Filter = "CSV|*.csv" };
        if (dialog.ShowDialog() != true) return;
        try { File.WriteAllText(dialog.FileName, App.Money.Book.Csv(), new UTF8Encoding(true)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Direction.Ask(null, T("Berkas tidak bisa disimpan.") + "\n" + ex.Message); }
    }
}
