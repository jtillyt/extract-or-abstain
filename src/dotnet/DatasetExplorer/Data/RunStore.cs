using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DatasetExplorer.Data;

/// <summary>
/// Run results from the repository's runs/ folder: every run's dev answers indexed by item, and
/// (loaded on demand) every RL training rollout. Test-split results are refused file by file.
/// </summary>
public sealed partial class RunStore
{
    public static readonly string Root = Path.Combine(RepoPaths.Root, "runs");

    private readonly string _root;
    private readonly IReadOnlySet<string> _testItemIds;
    private readonly List<string> _warnings = [];
    private readonly Dictionary<string, List<RunEval>> _evals = [];
    private Dictionary<string, List<RunRollout>> _rollouts = [];
    private Task? _rolloutLoad;

    private RunStore(string root, IReadOnlySet<string> testItemIds)
    {
        _root = root;
        _testItemIds = testItemIds;
    }

    public IReadOnlyList<RunInfo> Runs { get; private set; } = [];
    public IReadOnlyList<string> Warnings
    {
        get
        {
            lock (_warnings)
                return _warnings.ToList();
        }
    }
    public bool IsEmpty => Runs.Count == 0;
    public bool RolloutsLoaded { get; private set; }

    [GeneratedRegex(@"^R\d+$")]
    private static partial Regex TrainingRun();

    [GeneratedRegex(@"^(B[01])-(.+?)(?:-s(\d+))?$")]
    private static partial Regex Baseline();

    [GeneratedRegex(@"^dev_step(\d+)\.jsonl$")]
    private static partial Regex DevStep();

    public static RunStore Load(string root, IReadOnlySet<string> testItemIds)
    {
        var store = new RunStore(root, testItemIds);
        if (!Directory.Exists(root))
        {
            store.Warn(NoResults(root));
            return store;
        }

        var runs = new List<(RunInfo Info, List<(int Step, List<EvalRecord> Records)> Files)>();
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(dir);
            if (TrainingRun().IsMatch(name))
                runs.Add(store.LoadTrainingRun(dir, name));
            else if (Baseline().Match(name) is { Success: true } m)
                runs.Add(store.LoadBaseline(dir, name, m));
        }

        if (runs.Count == 0)
            store.Warn(NoResults(root)); // e.g. a first pull that failed after creating the folder

        var ordered = runs
            .OrderBy(r => r.Info.Group)
            .ThenBy(r => r.Info.Name, StringComparer.Ordinal)
            .ToList();
        for (var i = 0; i < ordered.Count; i++)
            ordered[i].Info.Order = i;
        store.Runs = ordered.Select(r => r.Info).ToList();

        foreach (var (info, files) in ordered)
        {
            foreach (var (step, records) in files)
            {
                foreach (var record in records)
                {
                    if (!store._evals.TryGetValue(record.ItemId, out var list))
                        store._evals[record.ItemId] = list = [];
                    list.Add(new RunEval(info, step, record));
                }
            }
        }
        foreach (var list in store._evals.Values)
            list.Sort((a, b) => (a.Run.Order, a.Step, a.Record.Sample ?? 0).CompareTo((b.Run.Order, b.Step, b.Record.Sample ?? 0)));
        return store;
    }

    private static string NoResults(string root) =>
        $"No run results at {root}. Put the run folders (R01..R45, B0-*, B1-*) in the repository's runs/ folder.";

    public IReadOnlyList<RunEval> EvalsFor(string itemId) =>
        _evals.TryGetValue(itemId, out var list) ? list : [];

    public IReadOnlyList<RunRollout> RolloutsFor(string itemId) =>
        _rollouts.TryGetValue(itemId, out var list) ? list : [];

    /// <summary>Reads every RL run's completions.jsonl once, off the UI thread. Later calls return the same task.</summary>
    public Task LoadRolloutsAsync()
    {
        if (_rolloutLoad is { IsFaulted: true })
            _rolloutLoad = null; // allow a retry after a failure
        return _rolloutLoad ??= Task.Run(LoadRollouts);
    }

    /// <summary>
    /// Whether some run answered this item with the given failure. Dev items use the eval records (all checkpoints,
    /// or only each run's last one with finalOnly); train items use the rollouts, if loaded.
    /// </summary>
    public bool HasFailure(string itemId, OutcomeCategory category, string? runName, bool finalOnly,
        Func<string, string> goldScaleOf)
    {
        var goldScale = goldScaleOf(itemId);
        foreach (var e in EvalsFor(itemId))
        {
            if (runName is not null && e.Run.Name != runName)
                continue;
            if (finalOnly && e.Run.Steps.Count > 0 && e.Step != e.Run.Steps[^1])
                continue;
            var r = e.Record;
            if (Outcomes.Classify(r.Variant, r.Outcome, r.Error, r.Rule, goldScale) == category)
                return true;
        }
        foreach (var x in RolloutsFor(itemId))
        {
            if (runName is not null && x.Run.Name != runName)
                continue;
            var r = x.Rollout;
            if (Outcomes.Classify(r.Variant, r.Outcome, r.Error, null, goldScale) == category)
                return true;
        }
        return false;
    }

    private (RunInfo, List<(int, List<EvalRecord>)>) LoadTrainingRun(string dir, string name)
    {
        var (group, label) = (RunGroup.RlBatch, name);
        var config = Path.Combine(dir, "config.json");
        if (File.Exists(config))
        {
            try
            {
                (group, label) = TrainingLabel(name, config);
            }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException)
            {
                Warn($"{Path.GetRelativePath(_root, config)}: unreadable ({ex.GetType().Name}); run shown without its settings");
            }
        }
        WarnStrayTestFiles(dir);

        var files = new List<(int, List<EvalRecord>)>();
        foreach (var path in Directory.EnumerateFiles(dir, "dev_step*.jsonl"))
        {
            var m = DevStep().Match(Path.GetFileName(path));
            if (!m.Success)
                continue;
            if (ReadEvalFile(path) is { } records)
                files.Add((int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), records));
        }
        files.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        var info = new RunInfo
        {
            Name = name,
            Group = group,
            Label = label,
            Steps = files.Select(f => f.Item1).ToList(),
            HasRollouts = File.Exists(Path.Combine(dir, "completions.jsonl")),
        };
        return (info, files);
    }

    private (RunInfo, List<(int, List<EvalRecord>)>) LoadBaseline(string dir, string name, Match m)
    {
        var label = $"{m.Groups[1].Value} · {m.Groups[2].Value}" + (m.Groups[3].Success ? $" · s{m.Groups[3].Value}" : "");
        WarnStrayTestFiles(dir);
        var files = new List<(int, List<EvalRecord>)>();
        var path = Path.Combine(dir, "dev.jsonl");
        if (File.Exists(path) && ReadEvalFile(path) is { } records)
            files.Add((0, records));
        var info = new RunInfo { Name = name, Group = RunGroup.Baseline, Label = label, Steps = [] };
        return (info, files);
    }

    /// <summary>Test-split results are never read; if one is here anyway, the allow-list leaked, so say so.</summary>
    private void WarnStrayTestFiles(string dir)
    {
        foreach (var path in Directory.EnumerateFiles(dir, "*.jsonl"))
        {
            if (Path.GetFileName(path).Contains("test", StringComparison.OrdinalIgnoreCase))
                Warn($"ignored {Path.GetRelativePath(_root, path)}: a test-split results file (never loaded)");
        }
    }

    private static (RunGroup, string) TrainingLabel(string name, string configPath)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(configPath));
        var root = json.RootElement;
        var args = root.TryGetProperty("args", out var a) ? a : default;
        string Arg(string key) => args.ValueKind == JsonValueKind.Object && args.TryGetProperty(key, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.GetRawText()
            : "";
        double Num(string key) => double.TryParse(Arg(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

        var seed = Arg("seed");
        if (root.TryGetProperty("method", out var method) && method.GetString() == "sft")
            return (RunGroup.Sft, $"{name} · SFT · lr {Num("lr").ToString("0e0", CultureInfo.InvariantCulture)} · s{seed}");
        var scale = Arg("scale");
        var group = scale == "group" ? RunGroup.RlGroup : RunGroup.RlBatch;
        return (group, $"{name} · {scale} · λ{Num("lam").ToString("g", CultureInfo.InvariantCulture)} · s{seed}");
    }

    /// <summary>Reads an eval file, or returns null (with a warning) if the test-split guard refuses it.</summary>
    private List<EvalRecord>? ReadEvalFile(string path)
    {
        var relative = Path.GetRelativePath(_root, path);
        var summary = Path.ChangeExtension(path, ".summary.json");
        if (!File.Exists(summary))
        {
            Warn($"skipped {relative}: no summary, so its split can't be checked");
            return null;
        }
        if (SummarySplit(summary) is var split && split != "dev")
        {
            Warn($"skipped {relative}: its summary says split '{split}'");
            return null;
        }

        var records = new List<EvalRecord>();
        var bad = 0;
        try
        {
            foreach (var line in File.ReadLines(path))
            {
                if (line.Length == 0)
                    continue;
                if (TryParseEval(line) is { } record)
                    records.Add(record);
                else
                    bad++;
            }
        }
        catch (IOException ex)
        {
            Warn($"skipped {relative}: {ex.Message}");
            return null;
        }
        if (records.Any(r => _testItemIds.Contains(r.ItemId)))
        {
            Warn($"skipped {relative}: it holds test-split items");
            return null;
        }
        if (bad > 0)
            Warn($"{relative}: skipped {bad} malformed line(s)");
        return records;
    }

    private static string SummarySplit(string summaryPath)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(summaryPath));
            return json.RootElement.TryGetProperty("provenance", out var p) && p.TryGetProperty("split", out var s)
                ? s.GetString() ?? "?"
                : "?";
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
        {
            return "?";
        }
    }

    private static EvalRecord? TryParseEval(string line)
    {
        try
        {
            using var json = JsonDocument.Parse(line);
            var e = json.RootElement;
            return new EvalRecord(
                Str(e, "item_id"), Str(e, "variant"), Str(e, "completion"), Bool(e, "truncated"), Int(e, "tokens") ?? 0,
                Str(e, "outcome"), OptStr(e, "rule"), OptStr(e, "error"), Bool(e, "sign_ignored"), Int(e, "sample"));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private void LoadRollouts()
    {
        var all = new Dictionary<string, List<RunRollout>>();
        foreach (var run in Runs.Where(r => r.HasRollouts))
        {
            var path = Path.Combine(_root, run.Name, "completions.jsonl");
            var relative = Path.GetRelativePath(_root, path);
            var rows = new List<RunRollout>();
            var bad = 0;
            try
            {
                foreach (var line in File.ReadLines(path))
                {
                    if (line.Length == 0)
                        continue;
                    try
                    {
                        using var json = JsonDocument.Parse(line);
                        var e = json.RootElement;
                        rows.Add(new RunRollout(run, new Rollout(Int(e, "step") ?? 0, Str(e, "item_id"), Str(e, "variant"),
                            Str(e, "outcome"), OptStr(e, "error"), Bool(e, "sign_ignored"), Dbl(e, "reward"), Str(e, "text"))));
                    }
                    catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
                    {
                        bad++;
                    }
                }
            }
            catch (IOException ex)
            {
                Warn($"skipped {relative}: {ex.Message}");
                continue;
            }
            if (rows.Any(r => _testItemIds.Contains(r.Rollout.ItemId)))
            {
                Warn($"skipped {relative}: it holds test-split items");
                continue;
            }
            if (bad > 0)
                Warn($"{relative}: skipped {bad} malformed line(s)");
            foreach (var row in rows)
            {
                if (!all.TryGetValue(row.Rollout.ItemId, out var list))
                    all[row.Rollout.ItemId] = list = [];
                list.Add(row);
            }
        }
        foreach (var list in all.Values)
        {
            var sorted = list.OrderBy(r => r.Run.Order).ThenBy(r => r.Rollout.Step).ToList(); // stable within a step
            list.Clear();
            list.AddRange(sorted);
        }
        _rollouts = all;
        RolloutsLoaded = true;
    }

    private void Warn(string message)
    {
        lock (_warnings)
            _warnings.Add(message);
    }

    private static string Str(JsonElement e, string name) => OptStr(e, name) ?? throw new KeyNotFoundException(name);

    private static string? OptStr(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    private static double Dbl(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
}
