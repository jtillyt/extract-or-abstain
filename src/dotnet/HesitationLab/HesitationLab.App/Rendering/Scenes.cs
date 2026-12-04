using HesitationLab.Core;

namespace HesitationLab.App.Rendering;

/// <summary>Everything the threshold plot draws. Immutable once built (arrays are never written again).</summary>
public sealed record ThresholdScene(
    IReadOnlyList<Item> Items,
    double[] AbstainP,
    double Lambda,
    int Selected,
    string Title,
    string Subtitle,
    bool Compact)
{
    public double Threshold => Lambda / (1 + Lambda);
}

/// <summary>One row of the λ = 1 vs λ = 3 box: an outcome, its sample count, its advantage at both λ and the change.</summary>
public sealed record CalloutRow(string Label, string At1, string At3, string Diff);

/// <summary>Shown for every group in the last batch; the heading says whether λ cancels, matters or has no signal.</summary>
public sealed record CalloutScene(string Heading, IReadOnlyList<CalloutRow> Rows, IReadOnlyList<string> WhyLines);

/// <summary>The group inspector's content: the selected item's last-step group, or a message.</summary>
public sealed record GroupScene(
    string Header,
    string? Message,
    GroupResult? Group,
    string[] RewardLabels,
    string[] AdvantageLabels,
    string MeanLabel,
    double Lambda,
    string StatsLine,
    string FormulaLine,
    CalloutScene? Callout);

/// <summary>One step of the training curves. NaN where a variant had no prompts in the step.</summary>
public readonly record struct StepPoint(
    int Step,
    float DAbstain,
    float AWrong,
    float AAbstain,
    float MeanReward,
    float ZeroSignal);

/// <summary>A prefix of an append-only buffer: entries below Count are never rewritten.</summary>
public sealed record CurvesScene(StepPoint[] Points, int Count);

/// <summary>
/// Append-only step history. Appending never rewrites existing slots, and growing copies to a new array,
/// so a CurvesScene captured earlier stays valid on the render thread.
/// </summary>
public sealed class HistoryBuffer
{
    private StepPoint[] _points = new StepPoint[256];

    public int Count { get; private set; }

    public void Append(StepPoint point)
    {
        if (Count == _points.Length)
            Array.Resize(ref _points, _points.Length * 2);
        _points[Count++] = point;
    }

    public CurvesScene Snapshot() => new(_points, Count);
}
