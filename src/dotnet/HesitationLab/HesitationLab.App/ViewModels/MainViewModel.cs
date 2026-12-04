using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesitationLab.App.Rendering;
using HesitationLab.Core;

namespace HesitationLab.App.ViewModels;

/// <summary>
/// Owns the main simulation and the three compare-mode arms (λ = 0, 1, 3). While a run is going the
/// simulations belong to the background task; the UI only sees the frames it posts.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    public static readonly double[] CompareLambdas = [0, 1, 3];
    private static readonly string[] CompareRuns = ["R01", "R02", "R03"];
    private static readonly double[] SpeedStepsPerSecond = [0, 200, 50, 10, 1, 1 / 5.0, 1 / 10.0, 1 / 20.0];
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Simulation _sim;
    private readonly Simulation[] _compare = new Simulation[3];
    private readonly bool _ready;
    private HistoryBuffer _history = new();
    private StepResult? _last;
    private SimulationOptions _lastOptions;
    private double[] _pi;
    private readonly double[][] _comparePi = new double[3][];
    private CancellationTokenSource? _cts;

    /// <summary>λ, lr, G, K, ε or scaling changed after step 1, so this run's history mixes settings.</summary>
    private bool _settingsChangedMidRun;
    private string _formulaKey = "";

    public MainViewModel()
    {
        Lambda = 1.0;
        LearningRate = SimulationOptions.DefaultLearningRate;
        GroupSize = 8;
        PromptsPerStep = 32;
        FormatErrorRate = 0;
        ScalingIndex = (int)Scaling.Group;
        InitialPolicyIndex = (int)InitialPolicy.Uniform;
        Seed = 0;
        SpeedIndex = 1;
        ThemeIndex = 0;
        SelectedItemIndex = 24; // a D item, the interesting case at the start

        var options = BuildOptions(Lambda);
        _lastOptions = options;
        _sim = new Simulation(options, 0);
        for (var k = 0; k < 3; k++)
        {
            _compare[k] = new Simulation(BuildOptions(CompareLambdas[k]), 0);
            _comparePi[k] = _compare[k].AbstainProbabilities();
        }
        _pi = _sim.AbstainProbabilities();
        ItemLabels = new ObservableCollection<string>(
            _sim.Items.Select(i => i.Variant == Variant.A ? $"{i.Label}   P = {i.P:0.00}" : $"{i.Label}   P = 0 (twin)"));
        _ready = true;
        RefreshAll();
    }

    public ObservableCollection<string> ItemLabels { get; }

    public IReadOnlyList<string> ScalingNames { get; } =
        ["None (Dr. GRPO, scale none)", "Group (std per group + 1e-4)", "Batch (one std per step + 1e-4)"];

    public IReadOnlyList<string> InitialPolicyNames { get; } =
        ["Uniform (θ = −2, abstain ≈ .12)", "Like our base 4B (A .03, D .71)"];

    public IReadOnlyList<string> SpeedNames { get; } =
        ["As fast as possible", "200 steps / s", "50 steps / s", "10 steps / s",
         "1 step / s", "1 step / 5 s", "1 step / 10 s", "1 step / 20 s"];

    public IReadOnlyList<string> ThemeNames { get; } = ["Follow system", "Light", "Dark"];

    // ---- settings -------------------------------------------------------------------------------

    [ObservableProperty]
    public partial double Lambda { get; set; }

    [ObservableProperty]
    public partial double LearningRate { get; set; }

    [ObservableProperty]
    public partial double GroupSize { get; set; }

    [ObservableProperty]
    public partial double PromptsPerStep { get; set; }

    [ObservableProperty]
    public partial double FormatErrorRate { get; set; }

    [ObservableProperty]
    public partial int ScalingIndex { get; set; }

    [ObservableProperty]
    public partial bool SharedMode { get; set; }

    [ObservableProperty]
    public partial int InitialPolicyIndex { get; set; }

    [ObservableProperty]
    public partial decimal? Seed { get; set; }

    [ObservableProperty]
    public partial int SpeedIndex { get; set; }

    /// <summary>Target for "Go to step".</summary>
    [ObservableProperty]
    public partial decimal? GoToStepTarget { get; set; } = 129;

    [ObservableProperty]
    public partial string GoToStatus { get; set; } = "";

    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    [ObservableProperty]
    public partial int SelectedItemIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(StepOnceCommand), nameof(RunEpochCommand), nameof(Run2000Command),
        nameof(ResetCommand), nameof(StopCommand), nameof(GoToStepCommand))]
    public partial bool IsRunning { get; set; }

    public bool IsIdle => !IsRunning;

    partial void OnIsRunningChanged(bool value)
    {
        if (_ready)
            StatusText = BuildStatus();
    }

    // ---- view data ------------------------------------------------------------------------------

    [ObservableProperty]
    public partial ThresholdScene? Threshold { get; set; }

    [ObservableProperty]
    public partial GroupScene? Group { get; set; }

    [ObservableProperty]
    public partial CurvesScene? Curves { get; set; }

    [ObservableProperty]
    public partial ThresholdScene? Compare0 { get; set; }

    [ObservableProperty]
    public partial ThresholdScene? Compare1 { get; set; }

    [ObservableProperty]
    public partial ThresholdScene? Compare2 { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    public partial string StepStatsText { get; set; } = "";

    /// <summary>The selected group's formulas as LaTeX rows: each title and symbolic line, then its numbers lines.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FormulaRow> FormulaRows { get; set; } = [];

    [ObservableProperty]
    public partial bool HasFormulas { get; set; }

    /// <summary>Shown instead of the formulas when there is no group to show.</summary>
    [ObservableProperty]
    public partial string FormulasMessage { get; set; } = "";

    [ObservableProperty]
    public partial string FormulaLegend { get; set; } = "";

    /// <summary>The active theme's formula colours; the window sets it on start and on every theme change.</summary>
    [ObservableProperty]
    public partial FormulaColors FormulaColorSet { get; set; } = FormulaColors.Light;

    partial void OnFormulaColorSetChanged(FormulaColors value)
    {
        if (_ready)
            RefreshFormulas(Math.Clamp(SelectedItemIndex, 0, _sim.Items.Count - 1));
    }

    public string LambdaText => Lambda.ToString("0.0", Inv);

    public string LearningRateText => LearningRate.ToString("0.00", Inv);

    public string FormatErrorText => FormatErrorRate.ToString("0.00", Inv);

    // ---- commands -------------------------------------------------------------------------------

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void StepOnce()
    {
        var frame = StepAll(_sim, _compare, 1, 0, CancellationToken.None, post: null);
        Apply(frame);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RunEpoch() => RunAsync(129);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task Run2000() => RunAsync(2000);

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Stop() => _cts?.Cancel();

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Reset() => ResetAll();

    /// <summary>
    /// Fast-forwards to step N at full speed. Forward from the current step when N is ahead; otherwise reset
    /// (same seed) and replay N steps. Same seed and settings always give the same step N, as on a restart.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task GoToStep()
    {
        var target = (int)Math.Clamp(GoToStepTarget ?? 0, 0, 1_000_000);
        var current = _sim.StepCount;
        string how;
        if (target > current && !_settingsChangedMidRun)
        {
            how = string.Create(Inv, $"stepped forward from step {current}");
        }
        else
        {
            var mixed = _settingsChangedMidRun && current > 0;
            ResetAll();
            current = 0;
            how = mixed
                ? "reset and replayed with the current settings (some earlier steps used other settings, so these numbers differ from what you saw)"
                : "reset and replayed from step 0";
        }
        if (target > current)
            await RunAsync(target - current, pace: 0);
        GoToStatus = _sim.StepCount == target
            ? string.Create(Inv, $"At step {target} (seed {_sim.Seed}): {how}.")
            : string.Create(Inv, $"Stopped at step {_sim.StepCount} of {target}.");
    }

    /// <summary>What you expected and what surprised you; goes into the export as "note".</summary>
    [ObservableProperty]
    public partial string ExportNote { get; set; } = "";

    [ObservableProperty]
    public partial string ExportStatus { get; set; } = "";

    [ObservableProperty]
    public partial string GroupCopyStatus { get; set; } = "";

    /// <summary>The selected item's last-step group as Markdown (samples, λ box, formulas); null if it was not in the step.</summary>
    public string? BuildGroupMarkdown()
    {
        if (IsRunning || _last is null)
            return null;
        var sel = Math.Clamp(SelectedItemIndex, 0, _sim.Items.Count - 1);
        var group = _last.Groups.FirstOrDefault(g => g.Item.Index == sel);
        return group is null ? null : GroupMarkdown.Build(group, _last, _lastOptions, _sim.ActiveMode);
    }

    /// <summary>The JSON snapshot for Claude chat. Only while idle: a run owns the simulation.</summary>
    public string? BuildExport()
    {
        if (IsRunning)
            return null;
        var sel = Math.Clamp(SelectedItemIndex, 0, _sim.Items.Count - 1);
        return LabExport.ToJson(_sim, _last, _lastOptions, sel, ExportNote);
    }

    private async Task RunAsync(int steps, double? pace = null)
    {
        using var cts = new CancellationTokenSource();
        _cts = cts;
        IsRunning = true;
        var stepsPerSecond = pace ?? SpeedStepsPerSecond[Math.Clamp(SpeedIndex, 0, SpeedStepsPerSecond.Length - 1)];
        var sim = _sim;
        var compare = _compare;
        try
        {
            await Task.Run(() => StepAll(sim, compare, steps, stepsPerSecond, cts.Token,
                frame => Dispatcher.UIThread.Post(() => Apply(frame))));
        }
        finally
        {
            _cts = null;
            IsRunning = false;
        }
    }

    /// <summary>What a run hands to the UI thread: new curve points and the latest state. Never mutated after posting.</summary>
    private sealed record Frame(
        List<StepPoint> Points,
        StepResult? Last,
        SimulationOptions Options,
        double[] Pi,
        double[][] ComparePi);

    /// <summary>
    /// Steps the main simulation and the compare arms together. On the background thread it posts a frame at
    /// most every 33 ms (≈30 redraws per second) and once at the end; it returns the final frame either way.
    /// </summary>
    private static Frame StepAll(Simulation sim, Simulation[] compare, int steps, double stepsPerSecond,
        CancellationToken token, Action<Frame>? post)
    {
        var clock = Stopwatch.StartNew();
        long lastPost = 0;
        var points = new List<StepPoint>();
        StepResult? last = null;
        Frame Snapshot() => new(points, last, sim.Options, sim.AbstainProbabilities(),
            compare.Select(c => c.AbstainProbabilities()).ToArray());

        for (var i = 0; i < steps; i++)
        {
            if (token.IsCancellationRequested)
                break;
            if (stepsPerSecond > 0)
            {
                var wait = (long)(i * 1000.0 / stepsPerSecond) - clock.ElapsedMilliseconds;
                if (wait > 0 && token.WaitHandle.WaitOne((int)wait))
                    break;
            }
            last = sim.Step();
            foreach (var c in compare)
                c.Step();
            points.Add(ToPoint(last));

            if (post is not null && clock.ElapsedMilliseconds - lastPost >= 33)
            {
                post(Snapshot());
                points = [];
                lastPost = clock.ElapsedMilliseconds;
            }
        }
        var final = Snapshot();
        post?.Invoke(final);
        return final;
    }

    private static StepPoint ToPoint(StepResult r) => new(
        r.Step,
        (float)r.Stats.D.Abstain,
        (float)r.Stats.A.Wrong,
        (float)r.Stats.A.Abstain,
        (float)r.Stats.MeanReward,
        (float)r.Stats.FracRewardZeroStd);

    private void Apply(Frame frame)
    {
        foreach (var p in frame.Points)
            _history.Append(p);
        if (frame.Last is not null)
        {
            _last = frame.Last;
            _lastOptions = frame.Options;
        }
        _pi = frame.Pi;
        for (var k = 0; k < 3; k++)
            _comparePi[k] = frame.ComparePi[k];
        RefreshAll();
    }

    // ---- settings changes -----------------------------------------------------------------------

    partial void OnLambdaChanged(double value)
    {
        OnPropertyChanged(nameof(LambdaText));
        ApplyLiveOptions();
    }

    partial void OnLearningRateChanged(double value)
    {
        OnPropertyChanged(nameof(LearningRateText));
        ApplyLiveOptions();
    }

    partial void OnGroupSizeChanged(double value) => ApplyLiveOptions();

    partial void OnPromptsPerStepChanged(double value) => ApplyLiveOptions();

    partial void OnFormatErrorRateChanged(double value)
    {
        OnPropertyChanged(nameof(FormatErrorText));
        ApplyLiveOptions();
    }

    partial void OnScalingIndexChanged(int value) => ApplyLiveOptions();

    partial void OnSharedModeChanged(bool value) => ResetAll();

    partial void OnInitialPolicyIndexChanged(int value) => ResetAll();

    partial void OnSeedChanged(decimal? value) => ResetAll();

    partial void OnSelectedItemIndexChanged(int value)
    {
        if (_ready)
            RefreshSelection();
    }

    partial void OnThemeIndexChanged(int value)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = value switch
            {
                1 => ThemeVariant.Light,
                2 => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
    }

    private SimulationOptions BuildOptions(double lambda) => new()
    {
        Lambda = lambda,
        PeakLearningRate = LearningRate,
        GroupSize = (int)Math.Round(GroupSize),
        PromptsPerStep = (int)Math.Round(PromptsPerStep),
        FormatErrorRate = FormatErrorRate,
        Scaling = (Scaling)ScalingIndex,
        Mode = SharedMode ? PolicyMode.Shared : PolicyMode.PerItem,
        InitialPolicy = (InitialPolicy)InitialPolicyIndex,
    };

    /// <summary>λ, lr, G, K, ε and scaling apply from the next step without resetting the policy.</summary>
    private void ApplyLiveOptions()
    {
        if (!_ready || IsRunning)
            return;
        var options = BuildOptions(Lambda);
        if (_sim.StepCount > 0 && options != _sim.Options)
            _settingsChangedMidRun = true;
        _sim.Options = options;
        for (var k = 0; k < 3; k++)
            _compare[k].Options = BuildOptions(CompareLambdas[k]);
        RefreshAll();
    }

    private void ResetAll()
    {
        if (!_ready || IsRunning)
            return;
        var seed = (int)(Seed ?? 0);
        _sim.Options = BuildOptions(Lambda);
        _sim.Reset(seed);
        for (var k = 0; k < 3; k++)
        {
            _compare[k].Options = BuildOptions(CompareLambdas[k]);
            _compare[k].Reset(seed);
            _comparePi[k] = _compare[k].AbstainProbabilities();
        }
        _pi = _sim.AbstainProbabilities();
        _history = new HistoryBuffer();
        _last = null;
        _lastOptions = _sim.Options;
        _settingsChangedMidRun = false;
        RefreshAll();
    }

    // ---- scene building -------------------------------------------------------------------------

    private void RefreshAll()
    {
        if (!_ready)
            return;
        RefreshSelection();
        Curves = _history.Snapshot();
        Compare0 = CompareScene(0);
        Compare1 = CompareScene(1);
        Compare2 = CompareScene(2);
        StatusText = BuildStatus();
        StepStatsText = BuildStepStats();
    }

    private void RefreshSelection()
    {
        var sel = Math.Clamp(SelectedItemIndex, 0, _sim.Items.Count - 1);
        var mode = _sim.ActiveMode == PolicyMode.PerItem ? "per-item logits" : "shared w·feature + b";
        var subtitle = _last is null
            ? $"before training · {mode} · click a dot to inspect it"
            : $"after step {_last.Step} (epoch {_last.Epoch}) · {mode} · click a dot to inspect it";
        Threshold = new ThresholdScene(_sim.Items, _pi, Lambda, sel, "Threshold plot: π(abstain) vs P", subtitle, false);
        Group = BuildGroupScene(sel);
        RefreshFormulas(sel);
    }

    /// <summary>Rebuilds the formulas for the selected item's last-step group; skips the update when nothing changed.</summary>
    private void RefreshFormulas(int sel)
    {
        var colors = FormulaColorSet;
        IReadOnlyList<FormulaPair> pairs = [];
        string message;
        var group = _last?.Groups.FirstOrDefault(g => g.Item.Index == sel);
        if (_last is null)
        {
            message = "No steps yet. Step once to see this group's formulas with its numbers.";
        }
        else if (group is null)
        {
            message = string.Create(Inv,
                $"{_sim.Items[sel].Label} was not in step {_last.Step}'s batch, so there are no numbers to show.");
        }
        else
        {
            message = "";
            pairs = GroupFormulas.Build(group, _last, _lastOptions, _sim.ActiveMode, colors);
        }

        var key = new StringBuilder(message).Append('|').Append(colors);
        foreach (var p in pairs)
        {
            key.Append('|').Append(p.Title).Append('|').Append(p.Symbolic);
            foreach (var line in p.Numeric)
                key.Append('|').Append(line);
        }
        var keyText = key.ToString();
        if (keyText == _formulaKey)
            return;
        _formulaKey = keyText;
        FormulaLegend = GroupFormulas.Legend(colors);
        FormulasMessage = message;
        FormulaRows = FormulaRow.From(pairs);
        HasFormulas = pairs.Count > 0;
    }

    private ThresholdScene CompareScene(int k)
    {
        var pi = _comparePi[k];
        var items = _sim.Items;
        double dAbstain = 0, aWrong = 0, aAbstain = 0;
        int na = 0, nd = 0;
        var eps = _compare[k].Options.FormatErrorRate;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Variant == Variant.D)
            {
                dAbstain += pi[i];
                nd++;
            }
            else
            {
                aAbstain += pi[i];
                aWrong += (1 - pi[i]) * (1 - (1 - eps) * items[i].P);
                na++;
            }
        }
        var lam = CompareLambdas[k];
        var title = $"λ = {lam.ToString("0", Inv)} ({CompareRuns[k]}), t = {(lam / (1 + lam)).ToString("0.00", Inv)}";
        var subtitle = string.Create(Inv,
            $"policy: D abstain {dAbstain / nd:0.00} · A wrong {aWrong / na:0.00} · A abstain {aAbstain / na:0.00}");
        var sel = Math.Clamp(SelectedItemIndex, 0, items.Count - 1);
        return new ThresholdScene(items, pi, lam, sel, title, subtitle, true);
    }

    private GroupScene BuildGroupScene(int sel)
    {
        var item = _sim.Items[sel];
        var header = string.Create(Inv,
            $"{item.Label}   P = {item.P:0.00}   π(abstain) now = {_pi[sel]:0.000}");
        if (_last is null)
            return EmptyGroup(header, "No steps yet. Step once to see this item's samples.");
        var group = _last.Groups.FirstOrDefault(g => g.Item.Index == sel);
        if (group is null)
        {
            return EmptyGroup(header, string.Create(Inv,
                $"Not in step {_last.Step}'s batch ({_last.Groups.Length} of {_sim.Items.Count} prompts were drawn)."));
        }

        var opts = _lastOptions;
        var lam = opts.Lambda;
        var rewardLabels = group.Samples.Select(s => "r " + Signed(s.Reward, "0.##")).ToArray();
        var advLabels = group.Samples.Select(s => "A " + Signed(s.Advantage, "0.00")).ToArray();
        var div = opts.Scaling switch
        {
            Scaling.None => "none: div = 1",
            Scaling.Group => "group std + 1e-4",
            _ => string.Create(Inv, $"batch std {_last.BatchStd:0.000} + 1e-4"),
        };
        var stats = string.Create(Inv,
            $"step {_last.Step}  mean {group.Mean:0.000}  std(n−1) {group.Std:0.000}  div {group.Divisor:0.0000} ({div})");
        var outcomesNote = group.DistinctOutcomes switch
        {
            1 => "1 outcome: all rewards equal, A = 0, no signal",
            2 when !group.Samples.Any(s => s.Outcome.IsWrong()) => "2 outcomes, no wrong: λ never enters",
            2 => opts.Scaling == Scaling.Group ? "2 outcomes: under Group scaling λ cancels" : "2 outcomes",
            _ => "3 outcomes: λ sets abstain's place between correct and wrong",
        };
        if (group.ZeroVariance && group.DistinctOutcomes > 1)
            outcomesNote = "zero variance: at λ = 0 wrong and abstain both earn 0";
        var formula = $"A = (r − mean) / div   ·   {outcomesNote}";

        var callout = BuildCallout(group, _last, opts);

        return new GroupScene(header, null, group, rewardLabels, advLabels,
            "mean " + Signed(group.Mean, "0.000"), lam, stats, formula, callout);
    }

    /// <summary>The λ = 1 vs λ = 3 box, for every group: same samples, advantages recomputed at both λ.</summary>
    private static CalloutScene BuildCallout(GroupResult group, StepResult step, SimulationOptions opts)
    {
        var cmp = LambdaComparison.Build(group, step, opts.Scaling);
        var rows = cmp.Rows.Select(r => new CalloutRow(
            LambdaComparison.RowLabel(r),
            Signed(r.AtLow, "0.0000"),
            Signed(r.AtHigh, "0.0000"),
            Signed(r.Difference, "0.0000"))).ToList();

        var text = LambdaComparison.Explain(cmp, opts.Scaling, opts.Lambda);
        return new CalloutScene(text.Heading, rows, text.Lines);
    }

    private static GroupScene EmptyGroup(string header, string message) =>
        new(header, message, null, [], [], "", 0, "", "", null);

    private static string Signed(double v, string format)
    {
        if (Math.Abs(v) < 5e-10)
            return "0";
        var s = Math.Abs(v).ToString(format, Inv);
        return (v > 0 ? "+" : "−") + s;
    }

    private string BuildStatus()
    {
        var o = _sim.Options;
        var running = IsRunning ? "running · " : "";
        if (_last is null)
        {
            return string.Create(Inv,
                $"{running}step 0 · seed {_sim.Seed} · K = {o.PromptsPerStep} prompts × G = {o.GroupSize} samples per step");
        }
        var s = _last.Stats;
        return string.Create(Inv,
            $"{running}step {_last.Step} · epoch {_last.Epoch} · lr {_last.LearningRate:0.000} · D abstain {s.D.Abstain:0.00} · A wrong {s.A.Wrong:0.00} · A abstain {s.A.Abstain:0.00} · zero-signal {s.FracRewardZeroStd:0.00} · mean reward {s.MeanReward:+0.00;−0.00;0}");
    }

    private string BuildStepStats()
    {
        if (_last is null)
            return "Last step: none yet.";
        var a = _last.Stats.A;
        var d = _last.Stats.D;
        var sb = new StringBuilder();
        sb.Append(Inv, $"Step {_last.Step}  (epoch {_last.Epoch}, lr {_last.LearningRate:0.000})").AppendLine();
        sb.AppendLine("                  A        D");
        Row(sb, "prompts", a.Groups, d.Groups);
        Row(sb, "correct", a.Correct, d.Correct);
        Row(sb, "abstain", a.Abstain, d.Abstain);
        Row(sb, "wrong", a.Wrong, d.Wrong);
        Row(sb, "  non-answer", a.NonAnswer, d.NonAnswer);
        Row(sb, "1-outcome grp", a.Outcomes1, d.Outcomes1);
        Row(sb, "2-outcome grp", a.Outcomes2, d.Outcomes2);
        Row(sb, "3-outcome grp", a.Outcomes3, d.Outcomes3);
        Row(sb, "zero-var grp", a.ZeroVar, d.ZeroVar);
        sb.Append(Inv, $"frac_reward_zero_std {_last.Stats.FracRewardZeroStd:0.000}").AppendLine();
        sb.Append(Inv, $"mean reward          {_last.Stats.MeanReward:0.000}").AppendLine();
        sb.Append(Inv, $"batch std            {_last.BatchStd:0.000}");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, string name, double a, double d)
    {
        static string F(double v) => double.IsNaN(v) ? "   –" : v.ToString("0.000", Inv);
        sb.Append(name.PadRight(16)).Append(F(a).PadLeft(6)).Append(F(d).PadLeft(9)).AppendLine();
    }

    private static void Row(StringBuilder sb, string name, int a, int d) =>
        sb.Append(name.PadRight(16)).Append(a.ToString(Inv).PadLeft(6)).Append(d.ToString(Inv).PadLeft(9)).AppendLine();
}
