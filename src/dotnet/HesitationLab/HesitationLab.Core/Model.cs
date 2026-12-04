using System.Collections.Immutable;

namespace HesitationLab.Core;

/// <summary>A: evidence present (answerable). D: the evidence deleted, gold = NOT STATED.</summary>
public enum Variant { A, D }

/// <summary>What the policy did with one completion.</summary>
public enum Choice { Answer, Abstain }

/// <summary>Graded outcome of one completion. WrongValue and NonAnswer are both "wrong" (reward −λ).</summary>
public enum Outcome { Correct, Abstain, WrongValue, NonAnswer }

/// <summary>The three outcome categories steplog.py counts: correct / abstain / wrong.</summary>
public enum OutcomeCategory { Correct, Abstain, Wrong }

/// <summary>Per-item logits, or one shared logistic model over a feature (θ_i = w·f_i + b).</summary>
public enum PolicyMode { PerItem, Shared }

/// <summary>Uniform: θ = −2 everywhere. LikeBase: A abstain ≈ .03, D abstain ≈ .71 (Round 1 base dev).</summary>
public enum InitialPolicy { Uniform, LikeBase }

/// <summary>TRL scale_rewards: none (Dr. GRPO), group std, or one batch std.</summary>
public enum Scaling { None, Group, Batch }

public static class OutcomeExtensions
{
    public static bool IsWrong(this Outcome outcome) => outcome is Outcome.WrongValue or Outcome.NonAnswer;

    public static OutcomeCategory Category(this Outcome outcome) => outcome switch
    {
        Outcome.Correct => OutcomeCategory.Correct,
        Outcome.Abstain => OutcomeCategory.Abstain,
        _ => OutcomeCategory.Wrong,
    };
}

/// <param name="Index">Position in the item list (0..39).</param>
/// <param name="QuestionId">Shared by an A item and its D twin.</param>
/// <param name="P">Probability that an answer is correct if the policy answers (0 for D items).</param>
/// <param name="Feature">Fixed noisy copy of P, the only thing the shared policy sees.</param>
public sealed record Item(int Index, int QuestionId, Variant Variant, double P, double Feature)
{
    public string Label => $"Q{QuestionId:00}-{Variant}";
}

public readonly record struct Sample(Choice Action, Outcome Outcome, double Reward, double Advantage);

/// <param name="Std">Sample standard deviation (n−1) of the group's rewards.</param>
/// <param name="Divisor">What the advantages were divided by: 1, group std + eps, or batch std + eps.</param>
/// <param name="DistinctOutcomes">1, 2 or 3 distinct outcome categories (correct / abstain / wrong).</param>
/// <param name="ZeroVariance">All rewards equal, so every advantage is zero.</param>
/// <param name="AbstainProbability">π(abstain) the group's samples were drawn with (the policy before this step's update).</param>
public sealed record GroupResult(
    Item Item,
    ImmutableArray<Sample> Samples,
    double Mean,
    double Std,
    double Divisor,
    int DistinctOutcomes,
    bool ZeroVariance,
    double AbstainProbability);

/// <summary>Per-variant rates for one step, as steplog.py logs them. NaN when the variant is absent.</summary>
public sealed record VariantStats(
    int Completions,
    double Correct,
    double Abstain,
    double Wrong,
    double NonAnswer,
    int Groups,
    double Outcomes1,
    double Outcomes2,
    double Outcomes3,
    double ZeroVar);

/// <param name="FracRewardZeroStd">TRL's frac_reward_zero_std: share of groups with zero reward variance.</param>
public sealed record StepStats(VariantStats A, VariantStats D, double FracRewardZeroStd, double MeanReward);

public sealed record StepResult(
    int Step,
    int Epoch,
    double LearningRate,
    ImmutableArray<GroupResult> Groups,
    double BatchStd,
    StepStats Stats);
