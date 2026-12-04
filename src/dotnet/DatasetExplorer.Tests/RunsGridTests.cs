using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using DatasetExplorer.Data;
using DatasetExplorer.Views;

namespace DatasetExplorer.Tests;

/// <summary>Headless checks of the Runs grid, detail pane and rollouts panel against the real local data.</summary>
[Collection("ui")]
public class RunsGridTests
{
    private const string DevItem = "c5036e83-ed8b-4267-89bc-2653be0e7ccc-A";
    private const string TrainItem = "83dcc128-9777-4ae2-ba55-50162ac43257-A";

    private static readonly RunStore Reference = RunStore.Load(RunStore.Root, new HashSet<string>());

    private static async Task<MainWindow> SelectAsync(string split, string itemId)
    {
        var w = await RunsTabTests.OpenRunsAsync();
        w.FindControl<ComboBox>("RunsSplit")!.SelectedItem = split;
        w.FindControl<TextBox>("RunsSearch")!.Text = itemId;
        var list = w.FindControl<ListBox>("RunsList")!;
        await RunsTabTests.SettleAsync(() => RunsTabTests.Count(list) is > 0 and < 4);
        list.SelectedItem = list.ItemsSource!.Cast<BuiltItem>().Single(i => i.ItemId == itemId);
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    private static List<Button> Cells(MainWindow w) =>
        w.FindControl<ContentControl>("RunsDetail")!.GetLogicalDescendants().OfType<Button>()
            .Where(b => b.Tag is CellSelection).ToList();

    private static string DetailText(MainWindow w) => string.Join("\n",
        w.FindControl<ContentControl>("RunsDetail")!.GetLogicalDescendants().OfType<Control>()
            .Where(c => c.Name == "RunsCellDetail")
            .SelectMany(c => c.GetLogicalDescendants().OfType<TextBlock>())
            .Select(t => t.Text));

    [AvaloniaFact]
    public async Task Grid_HasOneCellPerEvalOfTheItem()
    {
        var w = await SelectAsync("dev", DevItem);

        var cells = Cells(w);

        Assert.Equal(Reference.EvalsFor(DevItem).Count, cells.Count);
        Assert.Equal(8, cells.Count(c => ((CellSelection)c.Tag!).Run.Name == "B1-qwen3.5-4b"));
        Assert.Contains(cells, c => ((CellSelection)c.Tag!).Run.Name == "R01" && ((CellSelection)c.Tag!).Step == 129);
    }

    [AvaloniaFact]
    public async Task ClickingACell_ShowsItsRawOutput()
    {
        var w = await SelectAsync("dev", DevItem);
        var cell = Cells(w).First(c => ((CellSelection)c.Tag!).Run.Name == "R03" && ((CellSelection)c.Tag!).Step == 40);
        var expected = ((CellSelection)cell.Tag!).Eval!.Completion.Trim();

        cell.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        var detail = DetailText(w);
        Assert.Contains(expected, detail);
        Assert.Contains("R03", detail);
    }

    [AvaloniaFact]
    public async Task DeclinedCells_UseTheDeclinedBrush()
    {
        var w = await SelectAsync("dev", DevItem.Replace("-A", "-D"));

        var declined = Cells(w).Where(c => ((CellSelection)c.Tag!).Category == OutcomeCategory.Declined).ToList();

        Assert.NotEmpty(declined);
        Assert.All(declined, c => Assert.Same(RunsView.CategoryBrush(OutcomeCategory.Declined), c.Background));
        Assert.NotSame(RunsView.CategoryBrush(OutcomeCategory.Correct), RunsView.CategoryBrush(OutcomeCategory.Declined));
    }

    [AvaloniaFact]
    public async Task TrainItem_LoadsRolloutsOnRequest()
    {
        var w = await SelectAsync("train", TrainItem);
        var load = w.FindControl<ContentControl>("RunsDetail")!.GetLogicalDescendants().OfType<Button>()
            .Single(b => b.Name == "LoadRollouts");

        load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await RunsTabTests.SettleAsync(() => Cells(w).Count > 0);

        await Reference.LoadRolloutsAsync();
        var cells = Cells(w);
        Assert.Equal(Reference.RolloutsFor(TrainItem).Count, cells.Count);
        Assert.All(cells, c => Assert.NotNull(((CellSelection)c.Tag!).Rollout));
    }
}
