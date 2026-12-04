using HesitationLab.Core;

namespace HesitationLab.Tests;

public class AdvantageTests
{
    public static TheoryData<Scaling> AllScalings => new() { Scaling.None, Scaling.Group, Scaling.Batch };

    [Theory]
    [MemberData(nameof(AllScalings))]
    public void AdvantagesSumToZeroInEveryGroup(Scaling scaling)
    {
        var rng = new Random(7);
        const int g = 8;
        var rewards = new double[5 * g];
        var choices = new[] { 1.0, 0.0, -1.0, -3.0 };
        for (var i = 0; i < rewards.Length; i++)
            rewards[i] = choices[rng.Next(choices.Length)];

        var adv = Advantages.Compute(rewards, g, scaling);

        Assert.Equal(rewards.Length, adv.Length);
        for (var start = 0; start < adv.Length; start += g)
            Assert.Equal(0.0, adv.Skip(start).Take(g).Sum(), 9);
    }

    [Theory]
    [MemberData(nameof(AllScalings))]
    public void IdenticalRewardsGiveZeroAdvantages(Scaling scaling)
    {
        // Group 1 all-wrong, group 2 all-abstain: zero variance, so A = 0 (the 1e-4 eps prevents NaN).
        double[] rewards = [-1, -1, -1, -1, 0, 0, 0, 0];

        var adv = Advantages.Compute(rewards, 4, scaling);

        Assert.All(adv, a => Assert.Equal(0.0, a));
    }

    [Fact]
    public void GroupScalingTwoOutcomeGroupIsIdenticalAtLambda1And3()
    {
        Outcome[] outcomes = [Outcome.Correct, Outcome.WrongValue, Outcome.WrongValue, Outcome.Correct,
            Outcome.WrongValue, Outcome.NonAnswer, Outcome.Correct, Outcome.WrongValue];

        var at1 = Advantages.Compute(outcomes.Select(o => Rewards.Of(o, 1)).ToArray(), 8, Scaling.Group);
        var at3 = Advantages.Compute(outcomes.Select(o => Rewards.Of(o, 3)).ToArray(), 8, Scaling.Group);

        for (var i = 0; i < at1.Length; i++)
            Assert.Equal(at1[i], at3[i], tolerance: 1e-3); // equal up to the 1e-4 eps term
    }

    [Fact]
    public void GroupScalingThreeOutcomeGroupDependsOnLambda()
    {
        Outcome[] outcomes = [Outcome.Correct, Outcome.Abstain, Outcome.WrongValue, Outcome.Correct];

        var at1 = Advantages.Compute(outcomes.Select(o => Rewards.Of(o, 1)).ToArray(), 4, Scaling.Group);
        var at3 = Advantages.Compute(outcomes.Select(o => Rewards.Of(o, 3)).ToArray(), 4, Scaling.Group);

        Assert.NotEqual(at1[1], at3[1], 3);
    }

    // Expected values produced by src/extract/advantage.py step_advantages with GROUP patched to 4 and 3.
    public static TheoryData<double[], int, Scaling, double[]> HandComputed => new()
    {
        { [1, 0, -1, -1, 0, 0, 1, 1], 4, Scaling.None, [1.25, 0.25, -0.75, -0.75, -0.5, -0.5, 0.5, 0.5] },
        { [1, 0, -1, -1, 0, 0, 1, 1], 4, Scaling.Group,
            [1.3054460703, 0.2610892141, -0.7832676422, -0.7832676422, -0.8658754298, -0.8658754298, 0.8658754298, 0.8658754298] },
        { [1, 0, -1, -1, 0, 0, 1, 1], 4, Scaling.Batch,
            [1.4976822581, 0.2995364516, -0.8986093549, -0.8986093549, -0.5990729032, -0.5990729032, 0.5990729032, 0.5990729032] },
        { [1, 1, 1, -3, 0, 0], 3, Scaling.None, [0, 0, 0, -2, 1, 1] },
        { [1, 1, 1, -3, 0, 0], 3, Scaling.Group, [0, 0, 0, -1.1546338756, 0.5773169378, 0.5773169378] },
        { [1, 1, 1, -3, 0, 0], 3, Scaling.Batch, [0, 0, 0, -1.2909111208, 0.6454555604, 0.6454555604] },
    };

    [Theory]
    [MemberData(nameof(HandComputed))]
    public void MatchesAdvantagePy(double[] rewards, int groupSize, Scaling scaling, double[] expected)
    {
        var adv = Advantages.Compute(rewards, groupSize, scaling);

        Assert.Equal(expected.Length, adv.Length);
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], adv[i], 9);
    }

    [Fact]
    public void GroupDivisorIsSampleStdPlusEps()
    {
        // [0, 0, 0, 1]: mean .25, sample std sqrt(.75/3) = .5; div .5001, so A(1) = .75 / .5001.
        var adv = Advantages.Compute([0, 0, 0, 1], 4, Scaling.Group);

        Assert.Equal(0.75 / 0.5001, adv[3], 12);
        Assert.Equal(0.5, Advantages.SampleStd([0, 0, 0, 1]), 12);
    }

    [Fact]
    public void RewardCountNotMultipleOfGroupThrows()
    {
        Assert.Throws<ArgumentException>(() => Advantages.Compute([1, 0, 0], 2, Scaling.None));
    }
}
