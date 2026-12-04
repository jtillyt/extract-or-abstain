using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DatasetExplorer.Data;

[assembly: AvaloniaTestApplication(typeof(DatasetExplorer.Tests.TestApp))]

namespace DatasetExplorer.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Headless checks of the Runs tab against the real data in the repository (data/ and runs/).
/// </summary>
[Collection("ui")] // UI tests share MainWindow.RunsRoot; run them one at a time
public class RunsTabTests
{
    /// <summary>Opens the window, then the Runs tab, and waits for the run results to load.</summary>
    internal static async Task<MainWindow> OpenRunsAsync()
    {
        var w = await OpenAsync();
        w.FindControl<TabControl>("Tabs")!.SelectedIndex = 3;
        var list = w.FindControl<ListBox>("RunsList")!;
        var warnings = w.FindControl<TextBlock>("RunsWarnings")!;
        await SettleAsync(() => list.ItemsSource is not null || warnings.IsVisible);
        return w;
    }

    internal static async Task<MainWindow> OpenAsync()
    {
        var window = new MainWindow();
        window.Show();
        var status = window.FindControl<TextBlock>("StatusText")!;
        for (var i = 0; i < 1200 && !(status.Text ?? "").StartsWith("Loaded"); i++)
        {
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.StartsWith("Loaded", status.Text);
        return window;
    }

    internal static async Task SettleAsync(Func<bool> done)
    {
        for (var i = 0; i < 1200 && !done(); i++)
        {
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(done());
    }

    internal static int Count(ListBox list) => (list.ItemsSource as System.Collections.IList)?.Count ?? 0;

    [AvaloniaFact]
    public async Task ExistingTabsKeepTheirPlaces_RunsIsLast()
    {
        var w = await OpenAsync();
        var headers = w.FindControl<TabControl>("Tabs")!.Items.Cast<TabItem>().Select(t => t.Header as string).ToList();

        Assert.Equal(["Built items", "Raw documents", "Summary", "Runs"], headers);
    }

    [AvaloniaFact]
    public async Task RunsTab_ListsDevItems_AndOffersNoTestSplit()
    {
        var w = await OpenRunsAsync();

        Assert.Equal(["dev", "train"], w.FindControl<ComboBox>("RunsSplit")!.ItemsSource!.Cast<string>());
        Assert.Equal(813, Count(w.FindControl<ListBox>("RunsList")!));
    }

    [AvaloniaFact]
    public async Task RunsTab_FailureFilter_NarrowsAndFinalOnlyNarrowsFurther()
    {
        var w = await OpenRunsAsync();
        var list = w.FindControl<ListBox>("RunsList")!;

        w.FindControl<ComboBox>("RunsFailure")!.SelectedItem = Outcomes.DisplayName(OutcomeCategory.Gibberish);
        await SettleAsync(() => Count(list) < 813);
        var any = Count(list);
        w.FindControl<CheckBox>("RunsFinalOnly")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var final = Count(list);

        Assert.InRange(any, 1, 812);
        Assert.InRange(final, 0, any);
    }

    [AvaloniaFact]
    public async Task RunsTab_TrainFailureFilter_LoadsRollouts()
    {
        var w = await OpenRunsAsync();
        var list = w.FindControl<ListBox>("RunsList")!;
        w.FindControl<ComboBox>("RunsSplit")!.SelectedItem = "train";
        Dispatcher.UIThread.RunJobs();
        var all = Count(list);

        w.FindControl<ComboBox>("RunsFailure")!.SelectedItem = Outcomes.DisplayName(OutcomeCategory.Gibberish);
        await SettleAsync(() => Count(list) < all);

        Assert.InRange(Count(list), 1, all - 1);
    }
}
