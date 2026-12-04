namespace HesitationLab.Core;

/// <summary>Same: λ cancels. Different: λ changes the advantages. AllZero: one reward, no signal at any λ.</summary>
public enum LambdaComparisonKind { Same, Different, AllZero }

/// <summary>One outcome category of a group: how many samples, their reward and advantage at the two λ values.</summary>
public sealed record LambdaComparisonRow(
    OutcomeCategory Category,
    int Count,
    double RewardLow,
    double RewardHigh,
    double AtLow,
    double AtHigh)
{
    public double Difference => AtHigh - AtLow;
}

public sealed record LambdaComparisonText(string Heading, IReadOnlyList<string> Lines);

public sealed record LambdaComparisonResult(
    double LambdaLow,
    double LambdaHigh,
    LambdaComparisonKind Kind,
    IReadOnlyList<LambdaComparisonRow> Rows);

/// <summary>
/// The group's advantages recomputed at two λ values (default 1 and 3, our R02 / R03 arms) with the same samples.
/// Under Batch scaling the whole step's rewards are recomputed, since the batch std depends on λ too.
/// </summary>
public static class LambdaComparison
{
    private const double ZeroTolerance = 1e-9;

    /// <summary>
    /// "Same" allows a small gap: the 1e-4 eps is added to the std, which does not scale with λ, so a cancelled λ
    /// still moves the 4th decimal (e.g. 2.4742 vs 2.4747). A real λ effect is 2 to 3 orders of magnitude larger.
    /// </summary>
    public const double SameTolerance = 2e-3;

    public static LambdaComparisonResult Build(GroupResult group, StepResult step, Scaling scaling,
        double lambdaLow = 1, double lambdaHigh = 3)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(step);
        var low = AdvantagesAt(group, step, scaling, lambdaLow);
        var high = AdvantagesAt(group, step, scaling, lambdaHigh);

        var rows = new List<LambdaComparisonRow>();
        foreach (var category in new[] { OutcomeCategory.Correct, OutcomeCategory.Abstain, OutcomeCategory.Wrong })
        {
            var first = -1;
            var count = 0;
            for (var j = 0; j < group.Samples.Length; j++)
            {
                if (group.Samples[j].Outcome.Category() != category)
                    continue;
                if (first < 0)
                    first = j;
                count++;
            }
            if (first < 0)
                continue;
            var outcome = group.Samples[first].Outcome;
            rows.Add(new LambdaComparisonRow(category, count,
                Rewards.Of(outcome, lambdaLow), Rewards.Of(outcome, lambdaHigh), low[first], high[first]));
        }

        LambdaComparisonKind kind;
        if (rows.All(r => Math.Abs(r.AtLow) < ZeroTolerance && Math.Abs(r.AtHigh) < ZeroTolerance))
            kind = LambdaComparisonKind.AllZero;
        else if (rows.All(r => Math.Abs(r.Difference) <= SameTolerance * Math.Max(1, Math.Abs(r.AtLow))))
            kind = LambdaComparisonKind.Same;
        else
            kind = LambdaComparisonKind.Different;
        return new LambdaComparisonResult(lambdaLow, lambdaHigh, kind, rows);
    }

    private static double[] AdvantagesAt(GroupResult group, StepResult step, Scaling scaling, double lambda)
    {
        var g = group.Samples.Length;
        if (scaling != Scaling.Batch)
            return Advantages.Compute(group.Samples.Select(s => Rewards.Of(s.Outcome, lambda)).ToArray(), g, scaling);

        var index = step.Groups.IndexOf(group);
        if (index < 0)
            throw new ArgumentException("group is not part of step", nameof(group));
        var all = step.Groups.SelectMany(x => x.Samples).Select(s => Rewards.Of(s.Outcome, lambda)).ToArray();
        var adv = Advantages.Compute(all, g, Scaling.Batch);
        return adv.AsSpan(index * g, g).ToArray();
    }

    /// <summary>"correct (+1) ×6", "abstain (0) ×1", "wrong (−1 / −3) ×1".</summary>
    public static string RowLabel(LambdaComparisonRow r) => r.Category switch
    {
        OutcomeCategory.Correct => $"correct (+1) ×{r.Count}",
        OutcomeCategory.Abstain => $"abstain (0) ×{r.Count}",
        _ => $"wrong (−1 / −3) ×{r.Count}",
    };

    /// <summary>The box's heading and explanation lines (wrapped for the inspector; join them for prose).</summary>
    public static LambdaComparisonText Explain(LambdaComparisonResult cmp, Scaling scaling, double stepLambda)
    {
        ArgumentNullException.ThrowIfNull(cmp);
        var hasWrong = cmp.Rows.Any(r => r.Category == OutcomeCategory.Wrong);
        var scalingName = scaling switch
        {
            Scaling.None => "no scaling",
            Scaling.Group => "Group scaling",
            _ => "Batch scaling",
        };
        string heading;
        List<string> why;
        switch (cmp.Kind)
        {
            case LambdaComparisonKind.AllZero:
                heading = "One outcome: every advantage is 0 at λ = 1 and at λ = 3";
                why = ["All rewards in the group are equal, so r − mean = 0 for every sample.",
                       "This prompt gives no signal at any λ."];
                break;
            case LambdaComparisonKind.Same when scaling == Scaling.Group && hasWrong:
                heading = "Two rewards, Group scaling: λ = 1 and λ = 3 give the same advantages";
                why = ["Standardising two values depends only on their counts, so the gap (and λ) cancels.",
                       "Any change in the 4th decimal is the 1e-4 eps added to the std."];
                break;
            case LambdaComparisonKind.Same:
                heading = $"No wrong sample: λ never enters ({scalingName})";
                why = ["Only a wrong answer earns −λ; this group has none, so its rewards",
                       "and advantages are the same at every λ."];
                break;
            default:
                heading = $"λ changes these advantages ({scalingName})";
                why = scaling switch
                {
                    Scaling.None => ["No scaling: A = r − mean, so −λ enters directly. A bigger λ pushes",
                                     "wrong further below the mean and lifts correct and abstain."],
                    Scaling.Group => ["Three rewards: λ moves abstain's place between correct and wrong, so",
                                      "the standardised advantages change. Only these groups let λ matter here."],
                    _ => ["Batch scaling divides by one std for the whole step, and every wrong",
                          "in the step changes that std, so λ moves this group even without a wrong."],
                };
                break;
        }
        if (stepLambda is not (1.0 or 3.0))
            why.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The step ran at λ = {stepLambda:0.0#}; the chips above show that λ's advantages."));
        return new LambdaComparisonText(heading, why);
    }
}
