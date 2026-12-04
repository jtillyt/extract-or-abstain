using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using DatasetExplorer.Data;

namespace DatasetExplorer.Views;

/// <summary>How a table row, paragraph or sentence relates to the item being shown.</summary>
[Flags]
public enum Mark
{
    None = 0,
    Evidence = 1,
    Deleted = 2,
    Relevant = 4,
}

/// <summary>Builds the detail controls in code: tables, annotated paragraphs, key/value blocks.</summary>
public static class Ui
{
    public static readonly IBrush EvidenceBg = new SolidColorBrush(Color.Parse("#c9f0c9"));
    public static readonly IBrush DeletedBg = new SolidColorBrush(Color.Parse("#f8c9c9"));
    public static readonly IBrush DeletedEvidenceBg = new SolidColorBrush(Color.Parse("#f3a6a6"));
    public static readonly IBrush RelevantBg = new SolidColorBrush(Color.Parse("#e3eefc"));
    public static readonly IBrush HeaderBg = new SolidColorBrush(Color.Parse("#eeeeee"));
    public static readonly IBrush GridLine = new SolidColorBrush(Color.Parse("#cccccc"));
    public static readonly IBrush GoldFg = new SolidColorBrush(Color.Parse("#a34700"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#777777"));
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    public static TextBlock Heading(string text, double size = 15) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = FontWeight.SemiBold,
        Margin = new Thickness(0, 14, 0, 6),
        TextWrapping = TextWrapping.Wrap,
    };

    public static Control KeyValues(IEnumerable<(string Key, string? Value)> rows)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var r = 0;
        foreach (var (key, value) in rows)
        {
            if (value is null)
                continue;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = new TextBlock { Text = key, Foreground = Muted, Margin = new Thickness(0, 2, 14, 2) };
            var v = new SelectableTextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2) };
            Grid.SetRow(k, r);
            Grid.SetRow(v, r);
            Grid.SetColumn(v, 1);
            grid.Children.Add(k);
            grid.Children.Add(v);
            r++;
        }
        return grid;
    }

    public static Control Legend() => new WrapPanel
    {
        Margin = new Thickness(0, 4),
        Children =
        {
            Swatch(EvidenceBg, "evidence"),
            Swatch(DeletedBg, "removed in this variant"),
            Swatch(DeletedEvidenceBg, "evidence removed (D)"),
            Swatch(RelevantBg, "rel_paragraphs"),
            new TextBlock { Text = "gold number", Foreground = GoldFg, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center },
        },
    };

    private static Control Swatch(IBrush brush, string label) => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Margin = new Thickness(0, 0, 12, 0),
        Spacing = 4,
        Children =
        {
            new Border { Background = brush, Width = 14, Height = 14, BorderBrush = GridLine, BorderThickness = new Thickness(1) },
            new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
        },
    };

    private static IBrush? BackgroundFor(Mark mark) =>
        mark.HasFlag(Mark.Deleted) && mark.HasFlag(Mark.Evidence) ? DeletedEvidenceBg
        : mark.HasFlag(Mark.Deleted) ? DeletedBg
        : mark.HasFlag(Mark.Evidence) ? EvidenceBg
        : mark.HasFlag(Mark.Relevant) ? RelevantBg
        : null;

    /// <summary>The raw table as a grid, row 0 as the header, with a row-index column.</summary>
    public static Control Table(IReadOnlyList<IReadOnlyList<string>> table, Func<int, Mark> markOf, Regex? gold, bool showIndex = true)
    {
        if (table.Count == 0)
            return new TextBlock { Text = "(no table)", Foreground = Muted };
        var cols = table.Max(r => r.Count);
        var grid = new Grid();
        if (showIndex)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (var c = 0; c < cols; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        for (var r = 0; r < table.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var mark = markOf(r);
            var bg = BackgroundFor(mark) ?? (r == 0 ? HeaderBg : null);
            var deleted = mark.HasFlag(Mark.Deleted);

            if (showIndex)
            {
                var index = Cell(new TextBlock { Text = $"r{r}", Foreground = Muted, FontSize = 11 }, bg);
                Grid.SetRow(index, r);
                grid.Children.Add(index);
            }

            for (var c = 0; c < cols; c++)
            {
                var text = c < table[r].Count ? table[r][c] : "";
                var tb = new SelectableTextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = c == 0 ? 340 : 200,
                    FontWeight = r == 0 ? FontWeight.SemiBold : FontWeight.Normal,
                    TextAlignment = c == 0 ? TextAlignment.Left : TextAlignment.Right,
                };
                tb.Inlines = Inlines(text, gold, deleted);
                var cell = Cell(tb, bg);
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, showIndex ? c + 1 : c);
                grid.Children.Add(cell);
            }
        }

        var outer = new Border { BorderBrush = GridLine, BorderThickness = new Thickness(1, 1, 0, 0), Child = grid, HorizontalAlignment = HorizontalAlignment.Left };
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = outer,
        };
    }

    private static Border Cell(Control child, IBrush? bg) => new()
    {
        Background = bg,
        BorderBrush = GridLine,
        BorderThickness = new Thickness(0, 0, 1, 1),
        Padding = new Thickness(6, 3),
        Child = child,
    };

    private static InlineCollection Inlines(string text, Regex? gold, bool strike, IBrush? background = null)
    {
        var inlines = new InlineCollection();
        foreach (var (segment, isGold) in Text.SplitGold(text, gold))
        {
            var run = new Run(segment) { Background = background };
            if (isGold)
            {
                run.Foreground = GoldFg;
                run.FontWeight = FontWeight.Bold;
            }
            if (strike)
                run.TextDecorations = TextDecorations.Strikethrough;
            inlines.Add(run);
        }
        return inlines;
    }

    /// <summary>Paragraphs split into the build's sentences, each sentence prefixed by its index.</summary>
    public static Control Paragraphs(
        IReadOnlyList<RawParagraph> paragraphs,
        Func<int, Mark> paragraphMark,
        Func<int, int, Mark> sentenceMark,
        Regex? gold)
    {
        var panel = new StackPanel { Spacing = 8 };
        if (paragraphs.Count == 0)
            panel.Children.Add(new TextBlock { Text = "(no paragraphs)", Foreground = Muted });

        foreach (var p in paragraphs)
        {
            var pMark = paragraphMark(p.Order);
            var tags = new List<string>();
            if (pMark.HasFlag(Mark.Relevant))
                tags.Add("rel");
            if (pMark.HasFlag(Mark.Deleted))
                tags.Add("removed");

            var tb = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
            var inlines = new InlineCollection();
            var sentences = Text.Sentences(p.Text);
            for (var s = 0; s < sentences.Count; s++)
            {
                var sMark = sentenceMark(p.Order, s);
                if (s > 0)
                    inlines.Add(new Run(" "));
                inlines.Add(new Run($"⟨{s}⟩ ") { Foreground = Muted, FontSize = 10 });
                var bg = BackgroundFor(sMark & ~Mark.Relevant);
                foreach (var inline in Inlines(sentences[s], gold, sMark.HasFlag(Mark.Deleted) || pMark.HasFlag(Mark.Deleted), bg).ToList())
                    inlines.Add(inline);
            }
            tb.Inlines = inlines;

            var header = new TextBlock
            {
                Text = $"¶{p.Order}" + (tags.Count > 0 ? "  [" + string.Join(", ", tags) + "]" : ""),
                FontWeight = FontWeight.SemiBold,
                Foreground = Muted,
                FontSize = 12,
            };
            panel.Children.Add(new Border
            {
                Background = BackgroundFor(pMark),
                BorderBrush = GridLine,
                BorderThickness = new Thickness(3, 0, 0, 0),
                Padding = new Thickness(8, 4),
                Child = new StackPanel { Spacing = 2, Children = { header, tb } },
            });
        }
        return panel;
    }

    public static Control MonoText(string text) => new Border
    {
        Background = new SolidColorBrush(Color.Parse("#f7f7f7")),
        BorderBrush = GridLine,
        BorderThickness = new Thickness(1),
        Padding = new Thickness(8),
        Child = new SelectableTextBlock { Text = text, FontFamily = Mono, FontSize = 12, TextWrapping = TextWrapping.Wrap },
    };

    public static Border Card(Control child) => new()
    {
        BorderBrush = GridLine,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(10, 8),
        Margin = new Thickness(0, 0, 0, 8),
        Child = child,
    };

    public static Border Badge(string text, IBrush brush) => new()
    {
        Background = brush,
        CornerRadius = new CornerRadius(3),
        Padding = new Thickness(6, 1),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 12 },
    };
}
