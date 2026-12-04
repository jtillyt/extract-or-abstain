using System.Collections.Immutable;
using HesitationLab.Core;

namespace HesitationLab.Tests;

public class LambdaComparisonTests
{
    private const Outcome C = Outcome.Correct;
    private const Outcome Ab = Outcome.Abstain;
    private const Outcome W = Outcome.WrongValue;
    private const Outcome N = Outcome.NonAnswer;

    /// <summary>A step with the given groups (rewards at λ = 1), built the way Simulation builds one.</summary>
    private static StepResult MakeStep(Scaling scaling, params Outcome[][] groups)
    {
        var g = groups[0].Length;
        var all = groups.SelectMany(x => x).ToArray();
        var rewards = all.Select(o => Rewards.Of(o, 1)).ToArray();
        var adv = Advantages.Compute(rewards, g, scaling);
        var batchStd = Advantages.SampleStd(rewards);
        var built = ImmutableArray.CreateBuilder<GroupResult>();
        for (var p = 0; p < groups.Length; p++)
        {
            var span = rewards.AsSpan(p * g, g);
            var samples = Enumerable.Range(p * g, g)
                .Select(s => new Sample(all[s] == Ab ? Choice.Abstain : Choice.Answer, all[s], rewards[s], adv[s]))
                .ToImmutableArray();
            built.Add(new GroupResult(ToyData.Items[p], samples, Advantages.Mean(span), Advantages.SampleStd(span),
                Advantages.Divisor(scaling, span, batchStd), samples.Select(s => s.Outcome.Category()).Distinct().Count(),
                samples.All(s => s.Reward == samples[0].Reward), 0.2));
        }
        var groupsArr = built.ToImmutable();
        return new StepResult(1, 1, 1, groupsArr, batchStd, Simulation.ComputeStats(groupsArr));
    }

    private static readonly Outcome[] Other = [C, Ab, W, W, C, Ab, Ab, C];

    [Fact]
    public void Two_rewards_under_group_scaling_are_the_same()
    {
        var step = MakeStep(Scaling.Group, [C, C, W, W, W, C, W, W], Other);

        var cmp = LambdaComparison.Build(step.Groups[0], step, Scaling.Group);

        Assert.Equal(LambdaComparisonKind.Same, cmp.Kind);
        Assert.All(cmp.Rows, r => Assert.Equal(r.AtLow, r.AtHigh, 2));
    }

    [Fact]
    public void Three_outcomes_under_group_scaling_differ()
    {
        var step = MakeStep(Scaling.Group, [C, Ab, W, W, C, Ab, W, W], Other);

        var cmp = LambdaComparison.Build(step.Groups[0], step, Scaling.Group);

        Assert.Equal(LambdaComparisonKind.Different, cmp.Kind);
        var abstain = cmp.Rows.Single(r => r.Category == OutcomeCategory.Abstain);
        Assert.NotEqual(abstain.AtLow, abstain.AtHigh, 6);
    }

    [Theory]
    [InlineData(Scaling.None)]
    [InlineData(Scaling.Group)]
    [InlineData(Scaling.Batch)]
    public void One_outcome_is_all_zero(Scaling scaling)
    {
        var step = MakeStep(scaling, [W, W, W, W, W, W, W, W], Other);

        var cmp = LambdaComparison.Build(step.Groups[0], step, scaling);

        Assert.Equal(LambdaComparisonKind.AllZero, cmp.Kind);
        Assert.All(cmp.Rows, r => Assert.Equal(0.0, r.AtHigh));
    }

    [Fact]
    public void No_scaling_with_a_wrong_sample_differs_by_the_raw_gap()
    {
        var outcomes = new[] { C, C, W, W, W, C, W, W };
        var step = MakeStep(Scaling.None, outcomes, Other);

        var cmp = LambdaComparison.Build(step.Groups[0], step, Scaling.None);

        Assert.Equal(LambdaComparisonKind.Different, cmp.Kind);
        var wrong = cmp.Rows.Single(r => r.Category == OutcomeCategory.Wrong);
        Assert.Equal(-1 - (3 * 1 - 5 * 1) / 8.0, wrong.AtLow, 9);
        Assert.Equal(-3 - (3 * 1 - 5 * 3) / 8.0, wrong.AtHigh, 9);
    }

    [Fact]
    public void Batch_scaling_recomputes_the_whole_step_std()
    {
        // This group has no wrong sample, but the other group's −λ changes the batch std.
        var step = MakeStep(Scaling.Batch, [C, C, Ab, Ab, C, Ab, Ab, C], Other);

        var cmp = LambdaComparison.Build(step.Groups[0], step, Scaling.Batch);

        Assert.Equal(LambdaComparisonKind.Different, cmp.Kind);
        var all3 = step.Groups.SelectMany(g => g.Samples).Select(s => Rewards.Of(s.Outcome, 3)).ToArray();
        var expected = Advantages.Compute(all3, 8, Scaling.Batch)[0];
        Assert.Equal(expected, cmp.Rows.Single(r => r.Category == OutcomeCategory.Correct).AtHigh, 9);
    }

    [Fact]
    public void Rows_cover_every_sample_once_and_match_the_step_at_its_own_lambda()
    {
        var outcomes = new[] { C, Ab, W, N, C, Ab, W, W };
        var step = MakeStep(Scaling.Group, outcomes, Other);

        var cmp = LambdaComparison.Build(step.Groups[0], step, Scaling.Group);

        Assert.Equal(8, cmp.Rows.Sum(r => r.Count));
        var wrong = cmp.Rows.Single(r => r.Category == OutcomeCategory.Wrong);
        Assert.Equal(4, wrong.Count); // wrong values and non-answers share −λ
        Assert.Equal(step.Groups[0].Samples[2].Advantage, wrong.AtLow, 9); // the step ran at λ = 1
    }
}
