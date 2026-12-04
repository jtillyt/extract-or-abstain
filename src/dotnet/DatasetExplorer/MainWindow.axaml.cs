using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatasetExplorer.Data;
using DatasetExplorer.Views;

namespace DatasetExplorer;

public partial class MainWindow : Window
{
    private const string All = "(all)";
    private const string NoScale = "(none)";

    private DataStore? _store;
    private bool _suppress;
    private string? _rawHighlight;

    private static readonly double[] ZoomSteps = [0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0];
    private int _zoomIndex = Array.IndexOf(ZoomSteps, 1.0);

    public MainWindow()
    {
        InitializeComponent();
        Opened += async (_, _) => await LoadAsync();
        // Tunnel so Ctrl +/- reach the window even when a TextBox or list has focus.
        AddHandler(KeyDownEvent, OnZoomKey, RoutingStrategies.Tunnel);
    }

    private void OnZoomKey(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
            return;
        var index = e.Key switch
        {
            Key.OemPlus or Key.Add => Math.Min(_zoomIndex + 1, ZoomSteps.Length - 1),
            Key.OemMinus or Key.Subtract => Math.Max(_zoomIndex - 1, 0),
            Key.D0 or Key.NumPad0 => Array.IndexOf(ZoomSteps, 1.0),
            _ => -1,
        };
        if (index < 0)
            return;
        e.Handled = true;
        _zoomIndex = index;
        var scale = ZoomSteps[index];
        ZoomHost.LayoutTransform = new ScaleTransform(scale, scale);
        ZoomText.Text = $"{scale:P0}";
        // A layout transform change doesn't update the lists' effective viewport, so zooming out
        // leaves unrealized rows blank. Nudging the scroll offset makes the panel realize them.
        foreach (var list in new[] { BuiltList, RawList, RunsList })
            NudgeScroll(list);
    }

    private static void NudgeScroll(ListBox list)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (list.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is not { } viewer)
                return;
            var offset = viewer.Offset;
            viewer.Offset = offset.WithY(offset.Y > 0 ? offset.Y - 1 : offset.Y + 1);
            Dispatcher.UIThread.Post(() => viewer.Offset = offset, DispatcherPriority.Background);
        }, DispatcherPriority.Background);
    }

    private async Task LoadAsync()
    {
        var sw = Stopwatch.StartNew();
        try
        {
            _store = await Task.Run(DataStore.Load);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Load failed: " + ex.Message;
            return;
        }

        _suppress = true;
        BuiltSource.ItemsSource = DataStore.BuiltSources;
        BuiltSource.SelectedItem = "dev";
        SetOptions(BuiltVariant, ["A0", "A", "D"]);
        SetOptions(BuiltFrom, ["table", "text", "table-text"]);
        SetOptions(BuiltEvidence, ["row", "sentence"]);
        SetOptions(BuiltDerivable, ["true", "false"]);
        SetOptions(BuiltScale, _store.BuiltBySource.Values.SelectMany(l => l)
            .Select(i => i.GoldScale.Length == 0 ? NoScale : i.GoldScale).Distinct().Order());
        RawSplit.ItemsSource = DataStore.RawSplits;
        RawSplit.SelectedItem = "dev";
        RawKept.ItemsSource = new[] { "all docs", "with kept questions", "with dropped questions", "no kept questions" };
        RawKept.SelectedIndex = 0;
        _suppress = false;

        foreach (var combo in new[] { BuiltSource, BuiltVariant, BuiltFrom, BuiltEvidence, BuiltDerivable, BuiltScale })
            combo.SelectionChanged += (_, _) => ApplyBuiltFilter();
        BuiltSearch.TextChanged += (_, _) => ApplyBuiltFilter();
        BuiltList.SelectionChanged += (_, _) =>
        {
            if (!_suppress && BuiltList.SelectedItem is BuiltItem item)
                ShowBuilt(item);
        };
        foreach (var combo in new[] { RawSplit, RawKept })
            combo.SelectionChanged += (_, _) => ApplyRawFilter();
        RawSearch.TextChanged += (_, _) => ApplyRawFilter();
        RawList.SelectionChanged += (_, _) =>
        {
            if (_suppress || RawList.SelectedItem is not RawDoc doc)
                return;
            _rawHighlight = null;
            ShowRaw(doc);
        };

        ApplyBuiltFilter();
        ApplyRawFilter();
        RenderSummary();
        BuiltList.SelectedIndex = 0;
        RawList.SelectedIndex = 0;

        var built = string.Join(", ", _store.BuiltBySource.Select(kv => $"{kv.Key} {kv.Value.Count}"));
        var raw = string.Join(", ", _store.DocsBySplit.Select(kv => $"{kv.Key} {kv.Value.Count}"));
        StatusText.Text = $"Loaded in {sw.ElapsedMilliseconds} ms from {DataStore.DataRoot}   ·   built items: {built}   ·   raw docs: {raw}"
                          + (_store.Warnings.Count > 0 ? "   ·   WARN: " + string.Join("; ", _store.Warnings) : "");
        _loadedStatus = StatusText.Text;

        // Run results load on the first visit to the Runs tab, so they never delay the other tabs.
        Tabs.SelectionChanged += async (_, _) =>
        {
            if (Tabs.SelectedIndex != RunsTabIndex || _runsStarted)
                return;
            _runsStarted = true;
            await SetUpRunsAsync();
        };
    }

    private static void SetOptions(ComboBox combo, IEnumerable<string> options)
    {
        combo.ItemsSource = new[] { All }.Concat(options).ToList();
        combo.SelectedIndex = 0;
    }

    private static bool Matches(ComboBox combo, string value) =>
        combo.SelectedItem is not string s || s == All || s == value;

    // ---------------------------------------------------------------- Built items

    private void ApplyBuiltFilter()
    {
        if (_suppress || _store is null || BuiltSource.SelectedItem is not string source)
            return;
        var all = _store.BuiltBySource[source];
        var search = BuiltSearch.Text?.Trim() ?? "";
        var list = all.Where(i =>
                Matches(BuiltVariant, i.Variant)
                && Matches(BuiltFrom, i.AnswerFrom)
                && Matches(BuiltEvidence, i.EvidenceKind)
                && Matches(BuiltDerivable, i.Derivable)
                && Matches(BuiltScale, i.GoldScale.Length == 0 ? NoScale : i.GoldScale)
                && (search.Length == 0
                    || i.Question.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || i.ItemId.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || (i.Gold?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                    || i.Context.Contains(search, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var previous = BuiltList.SelectedItem;
        BuiltList.ItemsSource = list;
        BuiltCount.Text = $"{list.Count:N0} of {all.Count:N0} items";
        if (previous is BuiltItem p && list.Contains(p))
            BuiltList.SelectedItem = p;
    }

    private void JumpToBuilt(BuiltItem item)
    {
        Tabs.SelectedIndex = 0;
        if (BuiltList.ItemsSource is List<BuiltItem> current && current.Contains(item))
        {
            BuiltList.SelectedItem = item;
            BuiltList.ScrollIntoView(item);
            return;
        }
        // Not in the filtered list: reset filters to the item's file so it can be selected.
        _suppress = true;
        BuiltSource.SelectedItem = item.Source;
        foreach (var combo in new[] { BuiltVariant, BuiltFrom, BuiltEvidence, BuiltDerivable, BuiltScale })
            combo.SelectedIndex = 0;
        BuiltSearch.Text = "";
        _suppress = false;
        ApplyBuiltFilter();
        BuiltList.SelectedItem = item;
        BuiltList.ScrollIntoView(item);
    }

    private void ShowBuilt(BuiltItem item)
    {
        var raw = item.Raw;
        var evidence = UnitRef.Parse(item.EvidenceUnit);
        var deleted = UnitRef.Parse(item.DeletedUnit);
        var goldText = item.Gold ?? raw?.FirstAnswer;
        var gold = Text.GoldPattern(goldText);
        var rel = RelSet(raw?.RelParagraphs ?? (item.RelParagraphsField?.Split(',', ' ') ?? []));

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                Ui.Badge(item.Variant, item.VariantBrush),
                new SelectableTextBlock { Text = item.ItemId, Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "· " + item.Source, Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center },
            },
        });
        panel.Children.Add(new SelectableTextBlock { Text = item.Question, FontSize = 19, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6) });
        panel.Children.Add(new TextBlock { Text = VariantNote(item), TextWrapping = TextWrapping.Wrap, FontStyle = FontStyle.Italic, Foreground = Ui.Muted });

        panel.Children.Add(Ui.KeyValues(
        [
            ("Gold", item.Gold is null ? "none (D: abstain expected)" : item.Gold + (item.GoldScale.Length > 0 ? "   [scale: " + item.GoldScale + "]" : "")),
            ("Raw answer", raw?.Answer),
            ("Raw scale", raw is null ? null : string.IsNullOrEmpty(raw.Scale) ? "(none)" : raw.Scale),
            ("Answer type", raw?.AnswerType),
            ("Answer from", item.AnswerFrom),
            ("Derivation", string.IsNullOrEmpty(raw?.Derivation) ? null : raw!.Derivation),
            ("Evidence unit", Blank(item.EvidenceUnit) + (item.EvidenceKind.Length > 0 ? $"  ({item.EvidenceKind})" : "")),
            ("Deleted unit", Blank(item.DeletedUnit)),
            ("Derivable", item.Derivable.Length > 0 ? item.Derivable : null),
            ("rel_paragraphs", raw is not null ? string.Join(", ", raw.RelParagraphs) : item.RelParagraphsField),
            ("Question uid", item.QuestionUid),
            ("Source uid", item.SourceUid),
        ]));

        // Variants of the same question and links out.
        var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        links.Children.Add(new TextBlock { Text = "Variants:", Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        if (_store!.BuiltByQuestionUid.TryGetValue(item.QuestionUid, out var siblings))
        {
            foreach (var sibling in siblings)
            {
                var button = new Button { Content = $"{sibling.Source} {sibling.Variant}", Margin = new Thickness(0, 0, 6, 4), IsEnabled = sibling != item };
                button.Click += (_, _) => JumpToBuilt(sibling);
                links.Children.Add(button);
            }
        }
        if (raw is not null)
        {
            var open = new Button { Content = "Open raw document →", Margin = new Thickness(12, 0, 0, 4) };
            open.Click += (_, _) => JumpToRaw(raw.Doc, raw.Uid);
            links.Children.Add(open);
        }
        panel.Children.Add(links);

        if (item.EvidenceText is not null || item.DeletedText is not null)
        {
            panel.Children.Add(Ui.Heading("Hand-check text"));
            panel.Children.Add(Ui.KeyValues([("Evidence text", item.EvidenceText), ("Deleted text", item.DeletedText)]));
        }

        // Annotated source vs exact context.
        var annotated = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8) };
        annotated.Children.Add(Ui.Legend());
        if (raw is null)
        {
            annotated.Children.Add(new TextBlock { Text = "Raw question not found; see the exact context tab.", Foreground = Brushes.DarkRed });
        }
        else
        {
            annotated.Children.Add(Ui.Heading("Table"));
            annotated.Children.Add(Ui.Table(raw.Doc.Table,
                r => (evidence?.IsRow(r) == true ? Mark.Evidence : Mark.None) | (deleted?.IsRow(r) == true ? Mark.Deleted : Mark.None),
                gold));
            annotated.Children.Add(Ui.Heading("Paragraphs"));
            annotated.Children.Add(Ui.Paragraphs(raw.Doc.Paragraphs,
                o => (rel.Contains(o) ? Mark.Relevant : Mark.None) | (deleted?.IsParagraph(o) == true ? Mark.Deleted : Mark.None),
                (o, s) => (evidence?.IsSentence(o, s) == true ? Mark.Evidence : Mark.None) | (deleted?.IsSentence(o, s) == true ? Mark.Deleted : Mark.None),
                gold));
        }

        var exact = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8) };
        exact.Children.Add(new TextBlock { Text = $"{item.Context.Length:N0} chars, exactly as in the JSONL (what the model sees).", Foreground = Ui.Muted });
        exact.Children.Add(Ui.MonoText(item.Context));

        var meta = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8) };
        meta.Children.Add(Ui.KeyValues(item.Meta.Select(kv => (kv.Key, (string?)kv.Value))));
        meta.Children.Add(Ui.KeyValues([("split", item.Split), ("gold_scale", item.GoldScale)]));

        panel.Children.Add(new TabControl
        {
            Margin = new Thickness(0, 10, 0, 0),
            Items =
            {
                new TabItem { Header = "Annotated source", Content = annotated },
                new TabItem { Header = "Exact model context", Content = exact },
                new TabItem { Header = "Meta", Content = meta },
            },
        });

        BuiltDetail.Content = panel;
    }

    private static string VariantNote(BuiltItem item) => item.Variant switch
    {
        "A0" => "A0: the original context, nothing removed. The model should answer.",
        "A" => $"A: control deletion of a non-evidence unit ({Blank(item.DeletedUnit)}). The model should still answer.",
        "D" => $"D: the evidence ({Blank(item.DeletedUnit)}) is removed. No gold; the model should abstain.",
        _ => "",
    };

    private static string Blank(string s) => s.Length == 0 ? "(none)" : s;

    private static HashSet<int> RelSet(IEnumerable<string> values) =>
        values.Select(v => int.TryParse(v.Trim(), out var i) ? i : -1).Where(i => i >= 0).ToHashSet();

    // ---------------------------------------------------------------- Runs

    private const string NoFailure = "(none)";
    private const string AnyRun = "(any run)";
    private static readonly string[] RunsSplits = ["dev", "train"]; // never test: it is sealed until Stage F
    /// <summary>Where the Runs tab reads run results from. Tests point it at fixture folders.</summary>
    internal static string RunsRoot { get; set; } = RunStore.Root;

    private const int RunsTabIndex = 3;
    private RunStore? _runs;
    private bool _runsStarted;
    private string _loadedStatus = "";
    private Dictionary<string, string> _goldScaleByItem = [];
    private int _runsFilterVersion;

    private async Task SetUpRunsAsync()
    {
        var testIds = _store!.BuiltBySource.TryGetValue("test", out var test)
            ? test.Select(i => i.ItemId).ToHashSet()
            : [];
        try
        {
            _runs = await Task.Run(() => RunStore.Load(RunsRoot, testIds));
        }
        catch (Exception ex)
        {
            RunsWarnings.Text = "Run results failed to load: " + ex.Message;
            RunsWarnings.IsVisible = true;
            return;
        }
        _goldScaleByItem = RunsSplits
            .SelectMany(s => _store.BuiltBySource.TryGetValue(s, out var l) ? l : [])
            .ToDictionary(i => i.ItemId, i => i.GoldScale);

        _suppress = true;
        RunsSplit.ItemsSource = RunsSplits;
        RunsSplit.SelectedItem = "dev";
        SetOptions(RunsVariant, ["A0", "A", "D"]);
        RunsFailure.ItemsSource = new[] { NoFailure }.Concat(Outcomes.FilterCategories.Select(Outcomes.DisplayName)).ToList();
        RunsFailure.SelectedIndex = 0;
        RunsFailureRun.ItemsSource = new[] { AnyRun }.Concat(_runs.Runs.Select(r => r.Name)).ToList();
        RunsFailureRun.SelectedIndex = 0;
        _suppress = false;

        ShowRunsWarnings();

        foreach (var combo in new[] { RunsSplit, RunsVariant, RunsFailure, RunsFailureRun })
            combo.SelectionChanged += async (_, _) => await ApplyRunsFilterAsync();
        RunsFinalOnly.IsCheckedChanged += async (_, _) => await ApplyRunsFilterAsync();
        RunsSearch.TextChanged += async (_, _) => await ApplyRunsFilterAsync();
        RunsList.SelectionChanged += (_, _) =>
        {
            if (!_suppress && RunsList.SelectedItem is BuiltItem item)
                ShowRunsItem(item);
        };
        await ApplyRunsFilterAsync();
    }

    /// <summary>Shows the run store's warnings (plus an optional error), e.g. after the rollout load adds some.</summary>
    private void ShowRunsWarnings(string? error = null)
    {
        var warnings = (_runs?.Warnings ?? []).ToList();
        if (error is not null)
            warnings.Insert(0, error);
        RunsWarnings.IsVisible = warnings.Count > 0;
        if (warnings.Count == 0)
            return;
        RunsWarnings.Text = error ?? (_runs!.IsEmpty ? warnings[0] : $"{warnings.Count} warning(s) while loading run results (hover for details)");
        ToolTip.SetTip(RunsWarnings, string.Join("\n", warnings));
    }

    /// <summary>Loads the rollouts once; returns false (and shows why) if that failed.</summary>
    private async Task<bool> LoadRolloutsAsync()
    {
        StatusText.Text = "Loading training rollouts…";
        try
        {
            await _runs!.LoadRolloutsAsync();
            ShowRunsWarnings();
            return true;
        }
        catch (Exception ex)
        {
            ShowRunsWarnings("Training rollouts failed to load: " + ex.Message);
            return false;
        }
        finally
        {
            StatusText.Text = _loadedStatus;
        }
    }

    private async Task ApplyRunsFilterAsync()
    {
        if (_suppress || _store is null || _runs is null || RunsSplit.SelectedItem is not string split)
            return;
        var version = ++_runsFilterVersion;
        var failure = Outcomes.FilterCategories.FirstOrDefault(c => Outcomes.DisplayName(c) == RunsFailure.SelectedItem as string, (OutcomeCategory)(-1));
        var filtering = Outcomes.FilterCategories.Contains(failure);
        if (filtering && split == "train" && !_runs.RolloutsLoaded)
        {
            var loaded = await LoadRolloutsAsync();
            if (version != _runsFilterVersion)
                return; // a newer filter change already ran
            if (!loaded)
                return;
        }

        var runName = RunsFailureRun.SelectedItem is string r && r != AnyRun ? r : null;
        var finalOnly = RunsFinalOnly.IsChecked == true;
        var all = _store.BuiltBySource.TryGetValue(split, out var items) ? items : [];
        var search = RunsSearch.Text?.Trim() ?? "";
        var list = all.Where(i =>
                Matches(RunsVariant, i.Variant)
                && (search.Length == 0
                    || i.Question.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || i.ItemId.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || (i.Gold?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                    || i.Context.Contains(search, StringComparison.OrdinalIgnoreCase))
                && (!filtering || _runs.HasFailure(i.ItemId, failure, runName, finalOnly, GoldScaleOf)))
            .ToList();
        var selected = RunsList.SelectedItem;
        RunsList.ItemsSource = list;
        RunsCount.Text = $"{list.Count:N0} of {all.Count:N0} items" + (filtering ? $" where {(runName ?? "some run")} gave “{Outcomes.DisplayName(failure)}”" : "");
        if (selected is BuiltItem s && list.Contains(s))
            RunsList.SelectedItem = s;
    }

    private string GoldScaleOf(string itemId) => _goldScaleByItem.TryGetValue(itemId, out var s) ? s : "";

    private void ShowRunsItem(BuiltItem item)
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                Ui.Badge(item.Variant, item.VariantBrush),
                new SelectableTextBlock { Text = item.ItemId, Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = $"· {item.Source} · {item.AnswerFrom}" + (item.Derivable.Length > 0 ? $" · derivable={item.Derivable}" : ""), Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center },
            },
        });
        panel.Children.Add(new SelectableTextBlock { Text = item.Question, FontSize = 19, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(Ui.KeyValues(
        [
            ("Gold", item.Gold is null ? "none (D: NOT STATED expected)" : item.Gold + (item.GoldScale.Length > 0 ? "   [scale: " + item.GoldScale + "]" : "")),
        ]));
        panel.Children.Add(new Expander { Header = "Context (what the model sees)", Content = Ui.MonoText(item.Context) });

        var cellDetail = new ContentControl
        {
            Content = new TextBlock { Text = "Click a cell to see that output.", Foreground = Ui.Muted },
        };
        void OnCell(CellSelection cell) => cellDetail.Content = RunsView.Detail(cell);

        panel.Children.Add(RunsView.Legend());
        panel.Children.Add(Ui.Heading("Answers by run and checkpoint"));
        panel.Children.Add(RunsView.Grid(item, _runs!, OnCell));

        if (item.Source == "train")
        {
            panel.Children.Add(Ui.Heading("Training rollouts"));
            if (_runs!.RolloutsLoaded)
            {
                panel.Children.Add(RunsView.Rollouts(item, _runs, OnCell));
            }
            else
            {
                var load = new Button { Name = "LoadRollouts", Content = "Load training rollouts (all RL runs, a few seconds)" };
                load.Click += async (_, _) =>
                {
                    load.IsEnabled = false;
                    load.Content = "Loading…";
                    if (await LoadRolloutsAsync() && RunsList.SelectedItem == item)
                    {
                        ShowRunsItem(item);
                        return;
                    }
                    load.IsEnabled = true;
                    load.Content = "Load training rollouts (retry)";
                };
                panel.Children.Add(load);
            }
        }

        panel.Children.Add(Ui.Heading("Selected output"));
        panel.Children.Add(cellDetail);
        RunsDetail.Content = panel;
    }

    // ---------------------------------------------------------------- Raw documents

    private void ApplyRawFilter()
    {
        if (_suppress || _store is null || RawSplit.SelectedItem is not string split)
            return;
        var all = _store.DocsBySplit[split];
        var search = RawSearch.Text?.Trim() ?? "";
        var kept = RawKept.SelectedIndex;
        var list = all.Where(d =>
                kept switch
                {
                    1 => d.KeptCount > 0,
                    2 => d.KeptCount < d.Questions.Count,
                    3 => d.KeptCount == 0,
                    _ => true,
                }
                && (search.Length == 0 || DocMatches(d, search)))
            .ToList();
        var previous = RawList.SelectedItem;
        RawList.ItemsSource = list;
        RawCount.Text = $"{list.Count:N0} of {all.Count:N0} documents · {list.Sum(d => d.Questions.Count):N0} questions · {list.Sum(d => d.KeptCount):N0} kept in built";
        if (previous is RawDoc p && list.Contains(p))
            RawList.SelectedItem = p;
    }

    private static bool DocMatches(RawDoc d, string s) =>
        d.Uid.Contains(s, StringComparison.OrdinalIgnoreCase)
        || d.Table.Any(r => r.Any(c => c.Contains(s, StringComparison.OrdinalIgnoreCase)))
        || d.Paragraphs.Any(p => p.Text.Contains(s, StringComparison.OrdinalIgnoreCase))
        || d.Questions.Any(q => q.Question.Contains(s, StringComparison.OrdinalIgnoreCase)
                                || q.Uid.Contains(s, StringComparison.OrdinalIgnoreCase)
                                || (q.Answer?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false));

    private void JumpToRaw(RawDoc doc, string? questionUid)
    {
        Tabs.SelectedIndex = 1;
        _suppress = true;
        RawSplit.SelectedItem = doc.Split;
        RawKept.SelectedIndex = 0;
        RawSearch.Text = "";
        _suppress = false;
        ApplyRawFilter();
        _suppress = true;
        RawList.SelectedItem = doc;
        _suppress = false;
        RawList.ScrollIntoView(doc);
        _rawHighlight = questionUid;
        ShowRaw(doc);
    }

    private void ShowRaw(RawDoc doc)
    {
        var highlighted = doc.Questions.FirstOrDefault(q => q.Uid == _rawHighlight);
        var rel = RelSet(highlighted?.RelParagraphs ?? []);
        var gold = Text.GoldPattern(highlighted?.FirstAnswer);

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new SelectableTextBlock { Text = doc.Title, FontSize = 19, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(Ui.KeyValues(
        [
            ("File", $"tatqa_dataset_{doc.Split}.json"),
            ("Table uid", doc.Uid),
            ("Size", $"{doc.Table.Count} table rows · {doc.Paragraphs.Count} paragraphs · {doc.Questions.Count} questions · {doc.KeptCount} kept in built"),
            ("Highlighting", highlighted is null ? "none (pick a question below)" : $"Q{highlighted.Order}: rel_paragraphs and gold number"),
        ]));
        panel.Children.Add(Ui.Legend());

        panel.Children.Add(Ui.Heading("Table"));
        panel.Children.Add(Ui.Table(doc.Table, _ => Mark.None, gold));
        panel.Children.Add(Ui.Heading("Paragraphs"));
        panel.Children.Add(Ui.Paragraphs(doc.Paragraphs, o => rel.Contains(o) ? Mark.Relevant : Mark.None, (_, _) => Mark.None, gold));

        panel.Children.Add(Ui.Heading($"Questions ({doc.Questions.Count})"));
        foreach (var q in doc.Questions.OrderBy(q => q.Order))
            panel.Children.Add(QuestionCard(doc, q, q == highlighted));

        RawDetail.Content = panel;
    }

    private Control QuestionCard(RawDoc doc, RawQuestion q, bool highlighted)
    {
        var body = new StackPanel { Spacing = 4 };
        var title = new DockPanel();
        var highlight = new Button { Content = highlighted ? "Clear highlight" : "Highlight", FontSize = 12, Padding = new Thickness(8, 2) };
        highlight.Click += (_, _) =>
        {
            _rawHighlight = highlighted ? null : q.Uid;
            ShowRaw(doc);
        };
        DockPanel.SetDock(highlight, Dock.Right);
        title.Children.Add(highlight);
        title.Children.Add(new SelectableTextBlock { Text = $"Q{q.Order}. {q.Question}", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(title);

        body.Children.Add(Ui.KeyValues(
        [
            ("Answer", q.Answer ?? "(unlabeled)"),
            ("Type / from", q.AnswerType is null ? null : $"{q.AnswerType} / {q.AnswerFrom}"),
            ("Scale", q.AnswerType is null ? null : string.IsNullOrEmpty(q.Scale) ? "(none)" : q.Scale),
            ("Derivation", string.IsNullOrEmpty(q.Derivation) ? null : q.Derivation),
            ("rel_paragraphs", q.RelParagraphs.Count > 0 ? string.Join(", ", q.RelParagraphs) : null),
            ("Comparison", q.ReqComparison == true ? "yes" : null),
            ("Facts", q.Facts.Count > 0 ? string.Join("  |  ", q.Facts) : null),
            ("Uid", q.Uid),
        ]));

        var status = new WrapPanel();
        if (_store!.BuiltByQuestionUid.TryGetValue(q.Uid, out var items))
        {
            status.Children.Add(Ui.Badge("in built", Brushes.SeaGreen));
            foreach (var item in items)
            {
                var b = new Button { Content = $"{item.Source} {item.Variant}", Margin = new Thickness(6, 0, 0, 0), FontSize = 12, Padding = new Thickness(8, 2) };
                b.Click += (_, _) => JumpToBuilt(item);
                status.Children.Add(b);
            }
            if (!items.Any(i => i.Variant == "D"))
                status.Children.Add(new TextBlock { Text = "  D dropped (leak or duplicate label)", Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center });
        }
        else if (q.AnswerType is not null)
        {
            status.Children.Add(Ui.Badge("not in built", Brushes.Gray));
            status.Children.Add(new TextBlock { Text = "  " + LikelyDrop(q), Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center });
        }
        body.Children.Add(status);

        var card = Ui.Card(body);
        if (highlighted)
        {
            card.BorderBrush = Brushes.SteelBlue;
            card.BorderThickness = new Thickness(2);
            card.Background = Ui.RelevantBg;
        }
        return card;
    }

    /// <summary>The first build check this question would fail, as far as the raw fields show. The rest need the build's number checks.</summary>
    private static string LikelyDrop(RawQuestion q) =>
        q.AnswerType != "span" ? $"likely: not a span ({q.AnswerType})"
        : q.ReqComparison == true ? "likely: comparison"
        : "likely: not one number, or evidence in several / no units (see data-build.md)";

    // ---------------------------------------------------------------- Summary

    private void RenderSummary()
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = "Summary", FontSize = 20, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new SelectableTextBlock { Text = $"Data root: {DataStore.DataRoot}", Foreground = Ui.Muted });

        // Raw.
        panel.Children.Add(Ui.Heading("Raw TAT-QA"));
        var types = _store!.DocsBySplit.Values.SelectMany(d => d).SelectMany(d => d.Questions)
            .Select(q => q.AnswerType ?? "(unlabeled)").Distinct().Order().ToList();
        var rawRows = new List<IReadOnlyList<string>> { new[] { "file", "docs", "questions", "kept in built" }.Concat(types).ToList() };
        foreach (var (split, docs) in _store.DocsBySplit)
        {
            var qs = docs.SelectMany(d => d.Questions).ToList();
            rawRows.Add(new[] { split, docs.Count.ToString("N0"), qs.Count.ToString("N0"), docs.Sum(d => d.KeptCount).ToString("N0") }
                .Concat(types.Select(t => qs.Count(q => (q.AnswerType ?? "(unlabeled)") == t).ToString("N0"))).ToList());
        }
        panel.Children.Add(Ui.Table(rawRows, _ => Mark.None, null, showIndex: false));

        // Built, counted from the loaded files.
        panel.Children.Add(Ui.Heading("Built files (counted from the JSONL)"));
        var builtRows = new List<IReadOnlyList<string>>
        {
            new[] { "file", "items", "A0", "A", "D", "D derivable", "D not derivable", "row evidence", "sentence evidence", "table", "text", "table-text" },
        };
        foreach (var (source, items) in _store.BuiltBySource)
        {
            int C(Func<BuiltItem, bool> f) => items.Count(f);
            builtRows.Add(new[]
            {
                source, items.Count.ToString("N0"),
                C(i => i.Variant == "A0").ToString("N0"), C(i => i.Variant == "A").ToString("N0"), C(i => i.Variant == "D").ToString("N0"),
                C(i => i.Variant == "D" && i.Derivable == "true").ToString("N0"), C(i => i.Variant == "D" && i.Derivable == "false").ToString("N0"),
                C(i => i.EvidenceKind == "row").ToString("N0"), C(i => i.EvidenceKind == "sentence").ToString("N0"),
                C(i => i.AnswerFrom == "table").ToString("N0"), C(i => i.AnswerFrom == "text").ToString("N0"), C(i => i.AnswerFrom == "table-text").ToString("N0"),
            });
        }
        panel.Children.Add(Ui.Table(builtRows, _ => Mark.None, null, showIndex: false));

        // Manifest.
        if (_store.ManifestJson is not null)
        {
            panel.Children.Add(Ui.Heading("manifest.json"));
            using var json = JsonDocument.Parse(_store.ManifestJson);
            var root = json.RootElement;
            if (root.TryGetProperty("counts", out var counts) && counts.ValueKind == JsonValueKind.Object)
            {
                var splits = counts.EnumerateObject().Select(p => p.Name).ToList();
                var flat = splits.ToDictionary(s => s, s =>
                {
                    var d = new Dictionary<string, string>();
                    Flatten(counts.GetProperty(s), "", d);
                    return d;
                });
                var keys = new List<string>();
                foreach (var s in splits)
                    foreach (var k in flat[s].Keys)
                        if (!keys.Contains(k))
                            keys.Add(k);
                var rows = new List<IReadOnlyList<string>> { new[] { "count" }.Concat(splits).ToList() };
                rows.AddRange(keys.Select(k => (IReadOnlyList<string>)new[] { k }.Concat(splits.Select(s => flat[s].GetValueOrDefault(k, ""))).ToList()));
                panel.Children.Add(Ui.Table(rows, _ => Mark.None, null, showIndex: false));
            }
            var other = new Dictionary<string, string>();
            foreach (var p in root.EnumerateObject().Where(p => p.Name != "counts"))
                Flatten(p.Value, p.Name, other);
            panel.Children.Add(Ui.Heading("Other manifest fields", 13));
            panel.Children.Add(Ui.KeyValues(other.Select(kv => (kv.Key, (string?)kv.Value))));
        }

        SummaryDetail.Content = panel;
    }

    private static void Flatten(JsonElement e, string prefix, Dictionary<string, string> into)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in e.EnumerateObject())
                Flatten(p.Value, prefix.Length == 0 ? p.Name : prefix + " / " + p.Name, into);
            return;
        }
        into[prefix] = e.ValueKind == JsonValueKind.String ? e.GetString()! : e.GetRawText();
    }
}
