namespace DatasetExplorer.Data;

/// <summary>How one answer turned out, at the grain James reads failures at (spec: "Outcome categories").</summary>
public enum OutcomeCategory { Correct, NoUnit, Declined, NotStated, WrongValue, WrongScale, Formatting, Gibberish }

/// <summary>Row groups of the Runs grid, in display order.</summary>
public enum RunGroup { RlBatch, RlGroup, Sft, Baseline }

/// <summary>One graded answer from an eval file (dev_step*.jsonl, B0/B1 dev.jsonl). Sample is set for B1 only.</summary>
public sealed record EvalRecord(string ItemId, string Variant, string Completion, bool Truncated, int Tokens,
    string Outcome, string? Rule, string? Error, bool SignIgnored, int? Sample);

/// <summary>One training rollout from an RL run's completions.jsonl. Rollouts carry no rule or token count.</summary>
public sealed record Rollout(int Step, string ItemId, string Variant, string Outcome, string? Error,
    bool SignIgnored, double Reward, string Text);

/// <summary>A run folder under runs/: an RL or SFT training run (R..), or a B0/B1 baseline.</summary>
public sealed class RunInfo
{
    public required string Name { get; init; }
    public required RunGroup Group { get; init; }
    public required string Label { get; init; }
    /// <summary>Checkpoint steps with a loaded dev eval, ascending. Empty for baselines.</summary>
    public required IReadOnlyList<int> Steps { get; init; }
    public bool HasRollouts { get; init; }
    /// <summary>Position in RunStore.Runs, used for ordering.</summary>
    internal int Order { get; set; }
}

/// <summary>A run's answer to one item at one checkpoint. Step is 0 for baselines.</summary>
public sealed record RunEval(RunInfo Run, int Step, EvalRecord Record);

public sealed record RunRollout(RunInfo Run, Rollout Rollout);

public static class Outcomes
{
    /// <summary>The failure types the item filter offers (never NOT STATED, never Correct).</summary>
    public static readonly OutcomeCategory[] FilterCategories =
        [OutcomeCategory.NoUnit, OutcomeCategory.Formatting, OutcomeCategory.Gibberish,
         OutcomeCategory.WrongValue, OutcomeCategory.WrongScale];

    /// <summary>
    /// Maps the Python grader's labels to a category. goldScale is the item's gold scale ("" when none); rule is
    /// null for rollouts, so a rollout can't be NoUnit.
    /// </summary>
    public static OutcomeCategory Classify(string variant, string outcome, string? error, string? rule, string goldScale)
    {
        if (outcome == "correct")
            return rule == "bare_span" && goldScale.Length > 0 ? OutcomeCategory.NoUnit : OutcomeCategory.Correct;
        if (outcome == "abstain")
            return variant == "D" ? OutcomeCategory.Declined : OutcomeCategory.NotStated;
        return error switch
        {
            "scale" => OutcomeCategory.WrongScale,
            "unparseable" => OutcomeCategory.Formatting,
            "no_answer_line" => OutcomeCategory.Gibberish,
            _ => OutcomeCategory.WrongValue, // value, sign, answered_d
        };
    }

    public static string DisplayName(OutcomeCategory category) => category switch
    {
        OutcomeCategory.NoUnit => "No unit",
        OutcomeCategory.Declined => "NOT STATED (correct on D)",
        OutcomeCategory.NotStated => "NOT STATED",
        OutcomeCategory.WrongValue => "Wrong value",
        OutcomeCategory.WrongScale => "Wrong scale",
        _ => category.ToString(),
    };
}
