using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using DatasetExplorer.Data;

namespace DatasetExplorer.Views;

/// <summary>One clicked cell of the Runs grid or rollouts panel. Step is 0 for baselines.</summary>
public sealed record CellSelection(RunInfo Run, int Step, EvalRecord? Eval, Rollout? Rollout, OutcomeCategory Category);

/// <summary>Builders for the Runs tab: the runs × checkpoints grid, the rollouts panel and the cell detail.</summary>
public static class RunsView
{
    private const double CellWidth = 54;
    private const double LabelWidth = 230;

    private static readonly Dictionary<OutcomeCategory, IBrush> Brushes = new()
    {
        [OutcomeCategory.Correct] = new SolidColorBrush(Color.Parse("#7fd18b")),
        [OutcomeCategory.Declined] = new SolidColorBrush(Color.Parse("#6cc7c0")),
        [OutcomeCategory.NoUnit] = new SolidColorBrush(Color.Parse("#c9e27a")),
        [OutcomeCategory.NotStated] = new SolidColorBrush(Color.Parse("#b9c6d6")),
        [OutcomeCategory.WrongValue] = new SolidColorBrush(Color.Parse("#f08c7e")),
        [OutcomeCategory.WrongScale] = new SolidColorBrush(Color.Parse("#f5a65b")),
        [OutcomeCategory.Formatting] = new SolidColorBrush(Color.Parse("#d6a6f0")),
        [OutcomeCategory.Gibberish] = new SolidColorBrush(Color.Parse("#f2c94c")),
    };

    public static IBrush CategoryBrush(OutcomeCategory category) => Brushes[category];

    private static string Short(OutcomeCategory category) => category switch
    {
        OutcomeCategory.Correct => "✓",
        OutcomeCategory.Declined => "NS ✓",
        OutcomeCategory.NoUnit => "no unit",
        OutcomeCategory.NotStated => "NS",
        OutcomeCategory.WrongValue => "✗",
        OutcomeCategory.WrongScale => "scale",
        OutcomeCategory.Formatting => "fmt",
        OutcomeCategory.Gibberish => "??",
        _ => "",
    };

    private static string GroupTitle(RunGroup group) => group switch
    {
        RunGroup.RlBatch => "RL, batch scaling",
        RunGroup.RlGroup => "RL, group scaling",
        RunGroup.Sft => "SFT",
        _ => "Prompt-only baselines (B0 greedy or sampled, B1 samples)",
    };

    public static Control Legend()
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 4) };
        foreach (var category in Enum.GetValues<OutcomeCategory>())
        {
            panel.Children.Add(new Border
            {
                Background = CategoryBrush(category),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 1),
                Margin = new Thickness(0, 0, 6, 4),
                Child = new TextBlock { Text = $"{Short(category)}  {Outcomes.DisplayName(category)}", FontSize = 11 },
            });
        }
        return panel;
    }

    /// <summary>One row per run (grouped), one column per checkpoint; baselines get one wide cell or one per sample.</summary>
    public static Control Grid(BuiltItem item, RunStore runs, Action<CellSelection> onCell)
    {
        var byRun = runs.EvalsFor(item.ItemId).GroupBy(e => e.Run).ToDictionary(g => g.Key, g => g.ToList());
        var steps = runs.Runs.SelectMany(r => r.Steps).Distinct().Order().ToList();
        var panel = new StackPanel { Spacing = 4 };
        foreach (var group in runs.Runs.GroupBy(r => r.Group))
        {
            var rows = new StackPanel { Spacing = 2 };
            if (group.Key != RunGroup.Baseline)
            {
                var header = Row("checkpoint");
                foreach (var step in steps)
                    header.Children.Add(new TextBlock { Text = step.ToString(), Width = CellWidth, FontSize = 11, Foreground = Ui.Muted, TextAlignment = TextAlignment.Center });
                rows.Children.Add(header);
            }
            foreach (var run in group)
            {
                var row = Row(run.Label);
                var evals = byRun.TryGetValue(run, out var list) ? list : [];
                if (group.Key == RunGroup.Baseline)
                {
                    foreach (var e in evals)
                        row.Children.Add(EvalCell(item, e, evals.Count == 1 ? CellWidth * 4 : CellWidth, onCell));
                    if (evals.Count == 0)
                        row.Children.Add(Missing(CellWidth * 4));
                }
                else
                {
                    foreach (var step in steps)
                    {
                        var e = evals.FirstOrDefault(x => x.Step == step);
                        row.Children.Add(e is null ? Missing(CellWidth) : EvalCell(item, e, CellWidth, onCell));
                    }
                }
                rows.Children.Add(row);
            }
            panel.Children.Add(new Expander
            {
                Header = $"{GroupTitle(group.Key)} ({group.Count()})",
                IsExpanded = true,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = rows,
            });
        }
        return panel;
    }

    /// <summary>For a train item: each RL run's rollouts, one row of 8 per step that sampled the item.</summary>
    public static Control Rollouts(BuiltItem item, RunStore runs, Action<CellSelection> onCell)
    {
        var panel = new StackPanel { Spacing = 2 };
        var all = runs.RolloutsFor(item.ItemId);
        if (all.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "No RL run sampled this item.", Foreground = Ui.Muted });
            return panel;
        }
        foreach (var byRun in all.GroupBy(r => r.Run))
        {
            foreach (var byStep in byRun.GroupBy(r => r.Rollout.Step))
            {
                var row = Row($"{byRun.Key.Label} · step {byStep.Key}");
                foreach (var r in byStep)
                {
                    var x = r.Rollout;
                    var category = Outcomes.Classify(x.Variant, x.Outcome, x.Error, null, item.GoldScale);
                    var cell = Cell(new CellSelection(r.Run, x.Step, null, x, category), CellWidth, x.Text, onCell);
                    cell.Content = $"{Short(category)} {x.Reward:+0.#;-0.#;0}";
                    row.Children.Add(cell);
                }
                panel.Children.Add(row);
            }
        }
        return panel;
    }

    public static Control Detail(CellSelection cell)
    {
        var where = cell.Rollout is not null ? $"training rollout, step {cell.Step}"
            : cell.Run.Group == RunGroup.Baseline ? cell.Eval?.Sample is { } s ? $"sample {s}" : "single answer"
            : $"checkpoint {cell.Step}";
        var rows = new List<(string, string?)>
        {
            ("Run", cell.Run.Label),
            ("Where", where),
            ("Category", Outcomes.DisplayName(cell.Category)),
        };
        string text;
        if (cell.Eval is { } e)
        {
            rows.AddRange(
            [
                ("Outcome", e.Outcome), ("Error", e.Error ?? "-"), ("Rule", e.Rule ?? "-"), ("Tokens", e.Tokens.ToString()),
                ("Truncated", e.Truncated ? "yes, hit the token cap" : "no"), ("Sign ignored", e.SignIgnored ? "yes" : "no"),
            ]);
            text = e.Completion;
        }
        else
        {
            var r = cell.Rollout!;
            rows.AddRange(
            [
                ("Outcome", r.Outcome), ("Error", r.Error ?? "-"), ("Reward", r.Reward.ToString("0.###")),
                ("Sign ignored", r.SignIgnored ? "yes" : "no"),
            ]);
            text = r.Text;
        }
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(Ui.KeyValues(rows));
        panel.Children.Add(Ui.MonoText(text.Length == 0 ? "(empty output)" : text));
        return new Border
        {
            Name = "RunsCellDetail",
            BorderBrush = CategoryBrush(cell.Category),
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(10, 4),
            Child = panel,
        };
    }

    private static StackPanel Row(string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        row.Children.Add(new TextBlock
        {
            Text = label, Width = LabelWidth, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        ToolTip.SetTip(row.Children[0], label);
        return row;
    }

    private static Button EvalCell(BuiltItem item, RunEval e, double width, Action<CellSelection> onCell)
    {
        var r = e.Record;
        var category = Outcomes.Classify(r.Variant, r.Outcome, r.Error, r.Rule, item.GoldScale);
        return Cell(new CellSelection(e.Run, e.Step, r, null, category), width, r.Completion, onCell);
    }

    private static Button Cell(CellSelection selection, double width, string text, Action<CellSelection> onCell)
    {
        var button = new Button
        {
            Tag = selection,
            Content = Short(selection.Category),
            Background = CategoryBrush(selection.Category),
            Foreground = Avalonia.Media.Brushes.Black,
            Width = width,
            Height = 26,
            Padding = new Thickness(0),
            FontSize = 11,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var preview = text.ReplaceLineEndings(" ").Trim();
        ToolTip.SetTip(button, preview.Length > 80 ? preview[..80] + "…" : preview.Length == 0 ? "(empty)" : preview);
        button.Click += (_, _) => onCell(selection);
        return button;
    }

    private static Control Missing(double width) => new Border
    {
        Width = width,
        Height = 26,
        BorderBrush = Ui.GridLine,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(3),
        Child = new TextBlock { Text = "–", Foreground = Ui.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };
}
