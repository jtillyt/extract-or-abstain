using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DatasetExplorer.Data;

namespace DatasetExplorer.Tests;

/// <summary>UI regressions from the final review. Fixture roots go through MainWindow.RunsRoot.</summary>
[Collection("ui")]
public class RunsFixesTests
{
    private const string TrainItem = "83dcc128-9777-4ae2-ba55-50162ac43257-A";

    [AvaloniaFact]
    public async Task Startup_LeavesRunsUnloaded_UntilTheTabIsOpened()
    {
        var w = await RunsTabTests.OpenAsync();
        var list = w.FindControl<ListBox>("RunsList")!;

        Assert.Null(list.ItemsSource);
        Assert.DoesNotContain("run", w.FindControl<TextBlock>("StatusText")!.Text ?? "", StringComparison.OrdinalIgnoreCase);

        w.FindControl<TabControl>("Tabs")!.SelectedIndex = 3;
        await RunsTabTests.SettleAsync(() => RunsTabTests.Count(list) == 813);
    }

    [AvaloniaFact]
    public async Task EmptyRunResultsFolder_ShowsThePullMessage()
    {
        using var f = new Fixture();
        MainWindow.RunsRoot = f.Root;
        try
        {
            var w = await RunsTabTests.OpenRunsAsync();
            var warnings = w.FindControl<TextBlock>("RunsWarnings")!;

            Assert.True(warnings.IsVisible);
            Assert.Contains("runs/ folder", warnings.Text);
        }
        finally
        {
            MainWindow.RunsRoot = RunStore.Root;
        }
    }

    [AvaloniaFact]
    public async Task RolloutWarnings_AreShownAfterTheRolloutLoad()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.Write("R01/completions.jsonl", Fixture.Rollout(4, TrainItem), "{\"step\": 4, \"item_id\": \"" + TrainItem);
        MainWindow.RunsRoot = f.Root;
        try
        {
            var w = await RunsTabTests.OpenRunsAsync();
            var warnings = w.FindControl<TextBlock>("RunsWarnings")!;
            Assert.False(warnings.IsVisible);

            w.FindControl<ComboBox>("RunsSplit")!.SelectedItem = "train";
            w.FindControl<ComboBox>("RunsFailure")!.SelectedItem = Outcomes.DisplayName(OutcomeCategory.WrongValue);
            await RunsTabTests.SettleAsync(() => warnings.IsVisible);

            Assert.Contains(Path.Combine("R01", "completions.jsonl"), ToolTip.GetTip(warnings) as string);
        }
        finally
        {
            MainWindow.RunsRoot = RunStore.Root;
        }
    }

    [AvaloniaFact]
    public async Task Status_IsRestored_AfterOverlappingRolloutLoads()
    {
        var w = await RunsTabTests.OpenRunsAsync();
        var status = w.FindControl<TextBlock>("StatusText")!;
        var failure = w.FindControl<ComboBox>("RunsFailure")!;
        w.FindControl<ComboBox>("RunsSplit")!.SelectedItem = "train";

        failure.SelectedItem = Outcomes.DisplayName(OutcomeCategory.Gibberish);
        Dispatcher.UIThread.RunJobs();
        failure.SelectedItem = Outcomes.DisplayName(OutcomeCategory.WrongValue);
        await RunsTabTests.SettleAsync(() => !(status.Text ?? "").StartsWith("Loading training rollouts"));
        await Task.Delay(500);
        Dispatcher.UIThread.RunJobs();

        Assert.StartsWith("Loaded", status.Text);
    }
}
