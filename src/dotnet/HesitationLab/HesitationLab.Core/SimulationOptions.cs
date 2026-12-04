namespace HesitationLab.Core;

/// <summary>Settings for one toy GRPO run. Defaults follow our training config where one exists.</summary>
public sealed record SimulationOptions
{
    /// <summary>Toy-scale peak lr. The real runs used 1e-6 / 3e-6 on a 4B model; the numbers are not comparable.</summary>
    public const double DefaultLearningRate = 2.0;

    /// <summary>−λ for a wrong answer or a non-answer. Must be ≥ 0.</summary>
    public double Lambda { get; init; } = 1.0;

    public double PeakLearningRate { get; init; } = DefaultLearningRate;

    /// <summary>Steps of linear warm-up (constant_with_warmup, warmup 5).</summary>
    public int WarmupSteps { get; init; } = 5;

    /// <summary>G, completions per prompt (num_generations 8).</summary>
    public int GroupSize { get; init; } = 8;

    /// <summary>K, prompts per step (32 in the real runs).</summary>
    public int PromptsPerStep { get; init; } = 32;

    /// <summary>ε: chance an answer comes out as a non-answer (no ANSWER line / unparseable).</summary>
    public double FormatErrorRate { get; init; }

    public Scaling Scaling { get; init; } = Scaling.Group;

    public PolicyMode Mode { get; init; } = PolicyMode.PerItem;

    public InitialPolicy InitialPolicy { get; init; } = InitialPolicy.Uniform;

    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Lambda, nameof(Lambda));
        ArgumentOutOfRangeException.ThrowIfNegative(PeakLearningRate, nameof(PeakLearningRate));
        ArgumentOutOfRangeException.ThrowIfNegative(WarmupSteps, nameof(WarmupSteps));
        ArgumentOutOfRangeException.ThrowIfLessThan(GroupSize, 2, nameof(GroupSize));
        ArgumentOutOfRangeException.ThrowIfLessThan(PromptsPerStep, 1, nameof(PromptsPerStep));
        if (FormatErrorRate is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(FormatErrorRate), FormatErrorRate, "must be in [0, 1]");
    }
}
