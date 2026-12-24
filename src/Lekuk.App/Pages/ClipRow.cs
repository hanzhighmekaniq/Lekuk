using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.Core;
using Lekuk.App.Ui;
using Lekuk.Core.Shelf;

namespace Lekuk.App.Pages;

/// <summary>Satu teks yang pernah disalin. Klik menyalinnya lagi.</summary>
public static class ClipRow
{
    public static FrameworkElement Create(AppServices app, ClipItem item, bool compact = false)
    {
        var text = new TextBlock
        {
            Text = ClipboardHistory.Preview(item.Text), FontSize = 13, LineHeight = 17, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = compact ? TextWrapping.NoWrap : TextWrapping.Wrap,
            MaxHeight = compact ? 18 : 36, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 5),
        }.Own();
        bool copied = app.Shelf.JustCopied == item.Text;
        var state = Make.Text(copied ? T("Disalin") : L.Clock(item.At.ToLocalTime().DateTime), "Dim", 12);
        state.Margin = new Thickness(10, 0, 0, 0);
        if (copied) state.Tint("Accent");

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, -6, 0) };
        tools.Children.Add(Make.IconButton(item.IsPinned ? "\uE77A" : "\uE718", item.IsPinned ? T("Lepas sematan") : T("Sematkan"), () => app.Shelf.History.TogglePin(item.Id), true));
        var remove = Make.IconButton("\uE711", T("Hapus dari riwayat"), () => app.Shelf.History.Remove(item.Id), true);
        tools.Children.Add(remove);

        var row = Make.Row(text, () =>
        {
            if (app.Shelf.Copy(item.Text) && app.Settings.Current.ClipboardPasteOnClick) app.PasteIntoPrevious();
        }, state, tools);
        AutomationProperties.SetName(row, text.Text);
        Hover(false);
        row.MouseEnter += (_, _) => Hover(true);
        row.MouseLeave += (_, _) => Hover(false);
        return row;

        void Hover(bool over)
        {
            tools.Show(!compact && (over || item.IsPinned));
            remove.Show(over);
            state.Show(!over || compact || copied);
        }
    }
}
