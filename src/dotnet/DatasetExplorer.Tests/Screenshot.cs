using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DatasetExplorer.Data;

namespace DatasetExplorer.Tests;

/// <summary>
/// Not a test of behavior: renders the Runs tab for one dev item to a PNG so the layout can be looked at
/// without a screen. Set RUNS_SCREENSHOT to the output path to enable it; otherwise it does nothing.
/// </summary>
[Collection("ui")]
public class Screenshot
{
    [AvaloniaFact]
    public async Task RunsTabPng()
    {
        var path = Environment.GetEnvironmentVariable("RUNS_SCREENSHOT");
        if (string.IsNullOrEmpty(path))
            return;
        var w = await RunsTabTests.OpenRunsAsync();
        w.FindControl<TextBox>("RunsSearch")!.Text = "c5036e83-ed8b-4267-89bc-2653be0e7ccc-A";
        var list = w.FindControl<ListBox>("RunsList")!;
        await RunsTabTests.SettleAsync(() => RunsTabTests.Count(list) is > 0 and < 4);
        list.SelectedItem = list.ItemsSource!.Cast<BuiltItem>().Single(i => i.ItemId.EndsWith("-A"));
        Dispatcher.UIThread.RunJobs();
        w.Width = 1600;
        w.Height = 1300;
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()!.Save(path);
    }
}
