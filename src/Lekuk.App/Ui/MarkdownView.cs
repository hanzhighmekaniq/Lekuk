using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Lekuk.Core.Chat;

namespace Lekuk.App.Ui;

/// <summary>Jawaban AI dengan format Markdown sederhana. Saat jawabannya bertambah, hanya bagian yang berubah yang digambar ulang.</summary>
public sealed class MarkdownView(Func<string, bool> copy) : StackPanel
{
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas");
    private IReadOnlyList<MarkdownBlock> _blocks = [];

    public void Update(string text)
    {
        var next = Markdown.Parse(text);
        FlowDirection = Direction.Of(text);
        int same = 0;
        while (same < next.Count && same < _blocks.Count && next[same] == _blocks[same]) same++;
        Children.RemoveRange(same, Children.Count - same);
        for (int i = same; i < next.Count; i++)
        {
            var element = Create(next[i]);
            bool inList = i > 0 && IsItem(next[i]) && IsItem(next[i - 1]);
            element.Margin = new Thickness(element.Margin.Left, i == 0 ? 0 : inList ? 4 : 10, 0, 0);
            Children.Add(element);
        }
        _blocks = next;
    }

    private static bool IsItem(MarkdownBlock block) => block.Kind is BlockKind.Bullet or BlockKind.Number;

    private FrameworkElement Create(MarkdownBlock block)
    {
        switch (block.Kind)
        {
            case BlockKind.Code: return Code(block);
            case BlockKind.Rule:
                var line = new Border { Height = 1 };
                line.SetResourceReference(Border.BackgroundProperty, "Track");
                return line;
            case BlockKind.Bullet or BlockKind.Number:
                var item = new DockPanel { Margin = new Thickness(4 + block.Level * 18, 0, 0, 0) };
                var mark = Body(block.Kind == BlockKind.Bullet ? "•" : block.Mark);
                (mark.MinWidth, mark.Margin) = (block.Kind == BlockKind.Bullet ? 10 : 18, new Thickness(0, 0, 6, 0));
                mark.Tint("FgDim");
                item.Children.Add(mark);
                item.Children.Add(Body(block.Text));
                return item;
            default:
                var text = Body(block.Text);
                if (block.Kind == BlockKind.Heading) (text.FontWeight, text.FontSize) = (FontWeights.SemiBold, block.Level <= 2 ? 17 : 15);
                if (block.Kind == BlockKind.Quote) { text.Tint("FgDim"); text.Margin = new Thickness(16, 0, 0, 0); }
                return text;
        }
    }

    private static TextBlock Body(string text)
    {
        var block = new TextBlock { FontSize = 14, LineHeight = 21, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextWrapping = TextWrapping.Wrap };
        foreach (var span in Markdown.Inline(text))
        {
            Inline part = new Run(span.Text);
            if (span.Code)
            {
                (part.FontFamily, part.FontSize) = (Mono, 13);
                part.SetResourceReference(TextElement.BackgroundProperty, "Soft");
            }
            if (span.Bold) part.FontWeight = FontWeights.SemiBold;
            if (span.Italic) part.FontStyle = FontStyles.Italic;
            if (span.Link is { } address)
            {
                var link = new Hyperlink(part) { ToolTip = address };
                link.SetResourceReference(TextElement.ForegroundProperty, "Fg");
                link.Click += (_, _) => Shell.Open(address); // hanya http dan https yang dikenali sebagai tautan
                part = link;
            }
            block.Inlines.Add(part);
        }
        return block;
    }

    private Border Code(MarkdownBlock block)
    {
        var text = new TextBlock { Text = block.Text, FontFamily = Mono, FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 12, 10) };
        var head = new DockPanel { Margin = new Thickness(12, 4, 5, 0), MinHeight = 28 };
        var button = Make.CopyButton(() => copy(block.Text));
        DockPanel.SetDock(button, Dock.Right);
        head.Children.Add(button);
        head.Children.Add(Make.Text(block.Mark, "Dim", 12));
        var panel = new StackPanel();
        panel.Children.Add(head);
        panel.Children.Add(text);
        var box = new Border { CornerRadius = new CornerRadius(10), Child = panel }.Drawn();
        box.SetResourceReference(Border.BackgroundProperty, "Soft");
        return box;
    }
}
