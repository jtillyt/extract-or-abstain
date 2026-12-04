using System.Text.Json;
using DatasetExplorer.Data;

namespace DatasetExplorer.Tests;

/// <summary>A throwaway runs folder under the temp directory.</summary>
internal sealed class Fixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "runs-fixture-" + Guid.NewGuid().ToString("N"));

    public Fixture() => Directory.CreateDirectory(Root);

    public void Write(string relative, params string[] lines)
    {
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Join("\n", lines) + (lines.Length > 0 ? "\n" : ""));
    }

    public void Summary(string relativeJsonl, string split = "dev") =>
        Write(relativeJsonl.Replace(".jsonl", ".summary.json"),
            JsonSerializer.Serialize(new { provenance = new { split } }));

    /// <summary>A dev eval file plus its summary.</summary>
    public void Evals(string relativeJsonl, params string[] records)
    {
        Write(relativeJsonl, records);
        Summary(relativeJsonl);
    }

    public void RlConfig(string run, string scale, double lam, int seed) =>
        Write($"{run}/config.json",
            JsonSerializer.Serialize(new { run, args = new { run, lam, scale, seed, lr = 1e-6 } }));

    public void SftConfig(string run, double lr, int seed) =>
        Write($"{run}/config.json",
            JsonSerializer.Serialize(new { run, method = "sft", args = new { run, seed, lr } }));

    public static string Eval(string itemId, string outcome = "correct", string? error = null, string? rule = "bare_span",
        string completion = "ANSWER: 1", int? sample = null)
    {
        var variant = itemId[(itemId.LastIndexOf('-') + 1)..];
        var record = new Dictionary<string, object?>
        {
            ["item_id"] = itemId, ["question_uid"] = itemId[..itemId.LastIndexOf('-')], ["variant"] = variant,
            ["answer_from"] = "table", ["derivable"] = "", ["completion"] = completion, ["truncated"] = false,
            ["tokens"] = 5, ["outcome"] = outcome, ["rule"] = outcome == "correct" ? rule : null, ["error"] = error,
            ["sign_ignored"] = false,
        };
        if (sample is not null)
            record["sample"] = sample;
        return JsonSerializer.Serialize(record);
    }

    public static string Rollout(int step, string itemId, string outcome = "correct", double reward = 1.0) =>
        JsonSerializer.Serialize(new
        {
            step, item_id = itemId, variant = itemId[(itemId.LastIndexOf('-') + 1)..], outcome,
            error = (string?)null, sign_ignored = false, reward, text = "ANSWER: 1",
        });

    public RunStore Load(params string[] testItemIds) => RunStore.Load(Root, new HashSet<string>(testItemIds));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

public class RunStoreTests
{
    [Fact]
    public void Load_ReadsEvalsAcrossRunsAndSteps()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.Evals("R01/dev_step129.jsonl", Fixture.Eval("q1-A"));
        f.Evals("R01/dev_step20.jsonl", Fixture.Eval("q1-A", "wrong", "value"));
        f.Evals("B0-m/dev.jsonl", Fixture.Eval("q1-A", "abstain"));

        var evals = f.Load().EvalsFor("q1-A");

        Assert.Equal([("R01", 20), ("R01", 129), ("B0-m", 0)], evals.Select(e => (e.Run.Name, e.Step)));
        Assert.Equal("wrong", evals[0].Record.Outcome);
    }

    [Fact]
    public void Load_B1SamplesOrdered()
    {
        using var f = new Fixture();
        int[] order = [7, 2, 5, 0, 3, 6, 1, 4];
        f.Evals("B1-m/dev.jsonl", order.Select(s => Fixture.Eval("q1-A", sample: s)).ToArray());

        var evals = f.Load().EvalsFor("q1-A");

        Assert.Equal(Enumerable.Range(0, 8), evals.Select(e => e.Record.Sample!.Value));
    }

    [Theory]
    [InlineData("R03", "batch", 3.0, 0, "R03 · batch · λ3 · s0")]
    [InlineData("R11", "group", 1.0, 2, "R11 · group · λ1 · s2")]
    public void Label_RlRun(string run, string scale, double lam, int seed, string expected)
    {
        using var f = new Fixture();
        f.RlConfig(run, scale, lam, seed);

        var info = Assert.Single(f.Load().Runs);

        Assert.Equal(expected, info.Label);
        Assert.Equal(scale == "batch" ? RunGroup.RlBatch : RunGroup.RlGroup, info.Group);
    }

    [Fact]
    public void Label_SftRun()
    {
        using var f = new Fixture();
        f.SftConfig("R20", 1e-5, 2);

        var info = Assert.Single(f.Load().Runs);

        Assert.Equal("R20 · SFT · lr 1e-5 · s2", info.Label);
        Assert.Equal(RunGroup.Sft, info.Group);
    }

    [Theory]
    [InlineData("B1-qwen3.5-4b", "B1 · qwen3.5-4b")]
    [InlineData("B0-qwen3.6-27b-t07-s1", "B0 · qwen3.6-27b-t07 · s1")]
    public void Label_Baseline(string folder, string expected)
    {
        using var f = new Fixture();
        f.Evals($"{folder}/dev.jsonl", Fixture.Eval("q1-A"));

        var info = Assert.Single(f.Load().Runs);

        Assert.Equal(expected, info.Label);
        Assert.Equal(RunGroup.Baseline, info.Group);
    }

    [Fact]
    public void Runs_OrderedByGroupThenName()
    {
        using var f = new Fixture();
        f.Evals("B0-m/dev.jsonl", Fixture.Eval("q1-A"));
        f.SftConfig("R17", 1e-5, 0);
        f.RlConfig("R10", "group", 1, 0);
        f.RlConfig("R02", "batch", 1, 0);
        f.RlConfig("R01", "batch", 0, 0);

        Assert.Equal(["R01", "R02", "R10", "R17", "B0-m"], f.Load().Runs.Select(r => r.Name));
    }

    [Fact]
    public void Guard_SummarySaysTest_Skipped()
    {
        using var f = new Fixture();
        f.Write("B0-m/dev.jsonl", Fixture.Eval("q1-A"));
        f.Summary("B0-m/dev.jsonl", split: "test");

        var store = f.Load();

        Assert.Empty(store.EvalsFor("q1-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("B0-m", "dev.jsonl")));
    }

    [Fact]
    public void Guard_MissingSummary_Skipped()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.Write("R01/dev_step129.jsonl", Fixture.Eval("q1-A"));

        var store = f.Load();

        Assert.Empty(store.EvalsFor("q1-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("R01", "dev_step129.jsonl")));
    }

    [Fact]
    public void Guard_TestItemId_Skipped()
    {
        using var f = new Fixture();
        f.Evals("B0-m/dev.jsonl", Fixture.Eval("q1-A"), Fixture.Eval("t9-A"));

        var store = f.Load("t9-A");

        Assert.Empty(store.EvalsFor("q1-A"));
        Assert.Empty(store.EvalsFor("t9-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("B0-m", "dev.jsonl")));
    }

    [Fact]
    public async Task Guard_CompletionsNeedNoSummary()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.Write("R01/completions.jsonl", Fixture.Rollout(4, "t1-A"));
        var store = f.Load();

        await store.LoadRolloutsAsync();

        Assert.Single(store.RolloutsFor("t1-A"));
    }

    [Fact]
    public async Task Guard_CompletionsWithTestItem_Skipped()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.Write("R01/completions.jsonl", Fixture.Rollout(4, "t1-A"), Fixture.Rollout(4, "x9-A"));
        var store = f.Load("x9-A");

        await store.LoadRolloutsAsync();

        Assert.Empty(store.RolloutsFor("t1-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("R01", "completions.jsonl")));
    }

    [Fact]
    public void Load_SkipsMalformedLine_WithWarning()
    {
        using var f = new Fixture();
        f.Evals("B0-m/dev.jsonl", Fixture.Eval("q1-A"), Fixture.Eval("q2-A"), "{\"item_id\": \"q3-A\", \"compl");

        var store = f.Load();

        Assert.Single(store.EvalsFor("q1-A"));
        Assert.Single(store.EvalsFor("q2-A"));
        Assert.Single(store.Warnings, w => w.Contains(Path.Combine("B0-m", "dev.jsonl")));
    }

    [Fact]
    public void Load_RunWithoutEvals_IsListedEmpty()
    {
        using var f = new Fixture();
        f.SftConfig("R19", 1e-5, 1);

        var store = f.Load();

        var info = Assert.Single(store.Runs);
        Assert.Equal("R19", info.Name);
        Assert.Empty(info.Steps);
        Assert.Empty(store.EvalsFor("q1-A"));
    }

    [Fact]
    public void Load_IgnoresNonRunFolders()
    {
        using var f = new Fixture();
        f.Evals("dry-01/dev_step3.jsonl", Fixture.Eval("q1-A"));
        f.Evals("checks/eval-limit30.jsonl", Fixture.Eval("q1-A"));

        var store = f.Load();

        Assert.Empty(store.Runs);
        Assert.Empty(store.EvalsFor("q1-A"));
    }

    [Fact]
    public void Load_MissingRoot_IsEmptyWithMessage()
    {
        var store = RunStore.Load(Path.Combine(Path.GetTempPath(), "no-such-runs-" + Guid.NewGuid()), new HashSet<string>());

        Assert.True(store.IsEmpty);
        Assert.Contains("runs/ folder", Assert.Single(store.Warnings));
    }

    [Fact]
    public void Load_TruncatedConfig_ListsRunWithWarning()
    {
        using var f = new Fixture();
        f.Write("R01/config.json", "{\"run\": \"R01\", \"args\": {\"lam\": 1");
        f.Evals("R01/dev_step129.jsonl", Fixture.Eval("q1-A"));

        var store = f.Load();

        Assert.Equal("R01", Assert.Single(store.Runs).Name);
        Assert.Single(store.EvalsFor("q1-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("R01", "config.json")));
    }

    [Fact]
    public void Load_EmptyRoot_HasPullMessage()
    {
        using var f = new Fixture();

        var store = f.Load();

        Assert.True(store.IsEmpty);
        Assert.Contains("runs/ folder", Assert.Single(store.Warnings));
    }

    [Fact]
    public void Load_NonIntegerTokens_SkipsLineWithWarning()
    {
        using var f = new Fixture();
        f.Evals("B0-m/dev.jsonl", Fixture.Eval("q1-A"), Fixture.Eval("q2-A").Replace("\"tokens\":5", "\"tokens\":5.5"));

        var store = f.Load();

        Assert.Single(store.EvalsFor("q1-A"));
        Assert.Empty(store.EvalsFor("q2-A"));
        Assert.Contains(store.Warnings, w => w.Contains("malformed"));
    }

    [Fact]
    public void Guard_SummaryNotAnObject_Skipped()
    {
        using var f = new Fixture();
        f.Write("B0-m/dev.jsonl", Fixture.Eval("q1-A"));
        f.Write("B0-m/dev.summary.json", "[1, 2]");

        var store = f.Load();

        Assert.Empty(store.EvalsFor("q1-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("B0-m", "dev.jsonl")));
    }

    [Fact]
    public void Guard_StrayTestFile_Warned()
    {
        using var f = new Fixture();
        f.RlConfig("R03", "batch", 3, 0);
        f.Write("R03/test_step129.jsonl", Fixture.Eval("q1-A"));
        f.Write("B0-m/test.jsonl", Fixture.Eval("q1-A"));

        var store = f.Load();

        Assert.Empty(store.EvalsFor("q1-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("R03", "test_step129.jsonl")));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("B0-m", "test.jsonl")));
    }

    [Fact]
    public async Task Rollouts_UnreadableFile_WarnsAndContinues()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.RlConfig("R02", "batch", 1, 0);
        f.Write("R01/completions.jsonl", Fixture.Rollout(4, "t1-A"));
        f.Write("R02/completions.jsonl", Fixture.Rollout(4, "t1-A"));
        var store = f.Load();

        using (File.Open(Path.Combine(f.Root, "R02", "completions.jsonl"), FileMode.Open, FileAccess.Read, FileShare.None))
            await store.LoadRolloutsAsync();

        Assert.Single(store.RolloutsFor("t1-A"));
        Assert.Contains(store.Warnings, w => w.Contains(Path.Combine("R02", "completions.jsonl")));
    }

    [Fact]
    public async Task Rollouts_GroupedByRunAndStep()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        var lines = Enumerable.Repeat(Fixture.Rollout(61, "t1-A"), 8)
            .Concat(Enumerable.Repeat(Fixture.Rollout(4, "t1-A", "wrong", -1), 8))
            .ToArray();
        f.Write("R01/completions.jsonl", lines);
        var store = f.Load();

        Assert.True(store.Runs[0].HasRollouts);
        Assert.Empty(store.RolloutsFor("t1-A"));
        await store.LoadRolloutsAsync();

        var rollouts = store.RolloutsFor("t1-A");
        Assert.Equal(16, rollouts.Count);
        Assert.Equal(Enumerable.Repeat(4, 8).Concat(Enumerable.Repeat(61, 8)), rollouts.Select(r => r.Rollout.Step));
        Assert.True(store.RolloutsLoaded);
    }

    [Fact]
    public void HasFailure_AnyVsFinal()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.Evals("R01/dev_step20.jsonl", Fixture.Eval("q1-A", "wrong", "unparseable"));
        f.Evals("R01/dev_step129.jsonl", Fixture.Eval("q1-A"));
        var store = f.Load();
        static string NoScale(string _) => "";

        Assert.True(store.HasFailure("q1-A", OutcomeCategory.Formatting, null, finalOnly: false, NoScale));
        Assert.False(store.HasFailure("q1-A", OutcomeCategory.Formatting, null, finalOnly: true, NoScale));
        Assert.False(store.HasFailure("q1-A", OutcomeCategory.Formatting, "R02", finalOnly: false, NoScale));
    }

    [Fact]
    public async Task HasFailure_TrainItemUsesRollouts()
    {
        using var f = new Fixture();
        f.RlConfig("R01", "batch", 0, 0);
        f.Write("R01/completions.jsonl", JsonSerializer.Serialize(new
        {
            step = 4, item_id = "t1-A", variant = "A", outcome = "wrong", error = "no_answer_line",
            sign_ignored = false, reward = -1.0, text = "rambling",
        }));
        var store = f.Load();
        await store.LoadRolloutsAsync();

        Assert.True(store.HasFailure("t1-A", OutcomeCategory.Gibberish, "R01", finalOnly: true, _ => ""));
    }
}
