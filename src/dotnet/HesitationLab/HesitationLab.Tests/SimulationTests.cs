using HesitationLab.Core;

namespace HesitationLab.Tests;

public class SimulationTests
{
    [Fact]
    public void ToyDataMirrorsTwins()
    {
        var items = ToyData.Items;

        Assert.Equal(40, items.Count);
        Assert.Equal(20, items.Count(i => i.Variant == Variant.A));
        Assert.All(items.Where(i => i.Variant == Variant.D), i => Assert.Equal(0.0, i.P));
        var a = items.Where(i => i.Variant == Variant.A).ToList();
        Assert.Equal(6, a.Count(i => i.P is >= 0.05 and < 0.5));
        Assert.Equal(14, a.Count(i => i.P is >= 0.5 and <= 0.98));
        foreach (var q in a)
            Assert.Single(items, i => i.Variant == Variant.D && i.QuestionId == q.QuestionId);
    }

    [Fact]
    public void Lambda1PerItemGroupScalingConvergesToThresholdAfter2000Steps()
    {
        var options = new SimulationOptions
        {
            Lambda = 1,
            Mode = PolicyMode.PerItem,
            InitialPolicy = InitialPolicy.Uniform,
            PromptsPerStep = 40,
            Scaling = Scaling.Group,
            PeakLearningRate = SimulationOptions.DefaultLearningRate,
        };
        Assert.Equal(Scaling.Group, new SimulationOptions().Scaling); // the default the test relies on
        var sim = new Simulation(options, seed: 1);

        for (var s = 0; s < 2000; s++)
            sim.Step();

        for (var i = 0; i < sim.Items.Count; i++)
        {
            var p = sim.Items[i].P;
            var abstain = sim.AbstainProbability(i);
            if (p < 0.4)
                Assert.True(abstain > 0.9, $"item {i} P={p}: π(abstain)={abstain:F3}, want > .9");
            else if (p > 0.6)
                Assert.True(abstain < 0.1, $"item {i} P={p}: π(abstain)={abstain:F3}, want < .1");
        }
    }

    [Fact]
    public void Lambda0GivesDItemsNoSignal()
    {
        var options = new SimulationOptions
        {
            Lambda = 0,
            Mode = PolicyMode.PerItem,
            InitialPolicy = InitialPolicy.Uniform,
            PromptsPerStep = 40,
        };
        var sim = new Simulation(options, seed: 3);
        var dIndices = Enumerable.Range(0, sim.Items.Count).Where(i => sim.Items[i].Variant == Variant.D).ToArray();
        var start = dIndices.Average(sim.AbstainProbability);

        StepResult last = sim.Step();
        for (var s = 1; s < 500; s++)
            last = sim.Step();

        var end = dIndices.Average(sim.AbstainProbability);
        Assert.True(end <= start + 0.01, $"D abstain rose from {start:F3} to {end:F3}");
        Assert.All(last.Groups.Where(g => g.Item.Variant == Variant.D), g => Assert.True(g.ZeroVariance));
        Assert.All(last.Groups.Where(g => g.Item.Variant == Variant.D), g => Assert.All(g.Samples, x => Assert.Equal(0.0, x.Advantage)));
    }

    [Theory]
    [InlineData(PolicyMode.PerItem)]
    [InlineData(PolicyMode.Shared)]
    public void SameSeedGivesIdenticalStepSequence(PolicyMode mode)
    {
        var options = new SimulationOptions { Mode = mode, FormatErrorRate = 0.1, InitialPolicy = InitialPolicy.LikeBase };
        var a = new Simulation(options, seed: 42);
        var b = new Simulation(options, seed: 42);

        for (var s = 0; s < 60; s++)
            AssertSameStep(a.Step(), b.Step());

        a.Reset(9);
        b.Reset(9);
        AssertSameStep(a.Step(), b.Step());
    }

    [Fact]
    public void DifferentSeedsDiffer()
    {
        var a = new Simulation(new SimulationOptions(), seed: 1).Step();
        var b = new Simulation(new SimulationOptions(), seed: 2).Step();

        Assert.NotEqual(Describe(a), Describe(b));
    }

    [Fact]
    public void WarmupRisesLinearlyThenConstant()
    {
        const double peak = 2.0;
        double[] expected = [0.4, 0.8, 1.2, 1.6, 2.0, 2.0, 2.0];
        for (var step = 1; step <= expected.Length; step++)
            Assert.Equal(expected[step - 1], Schedule.LearningRate(step, peak, 5), 12);

        var sim = new Simulation(new SimulationOptions { PeakLearningRate = peak, WarmupSteps = 5 }, 0);
        var lrs = Enumerable.Range(0, 8).Select(_ => sim.Step().LearningRate).ToArray();
        Assert.Equal([0.4, 0.8, 1.2, 1.6, 2.0, 2.0, 2.0, 2.0], lrs.Select(x => Math.Round(x, 12)));
    }

    [Fact]
    public void PromptsAreDrawnWithoutReplacementAndEpochsCount()
    {
        var sim = new Simulation(new SimulationOptions { PromptsPerStep = 8 }, 5);

        var seen = new HashSet<int>();
        for (var s = 0; s < 5; s++)
        {
            var r = sim.Step();
            Assert.Equal(1, r.Epoch);
            Assert.Equal(8, r.Groups.Length);
            foreach (var g in r.Groups)
                Assert.True(seen.Add(g.Item.Index));
        }
        Assert.Equal(40, seen.Count);
        Assert.Equal(2, sim.Step().Epoch);
    }

    [Fact]
    public void LikeBasePresetMatchesRound1Rates()
    {
        foreach (var mode in new[] { PolicyMode.PerItem, PolicyMode.Shared })
        {
            var sim = new Simulation(new SimulationOptions { Mode = mode, InitialPolicy = InitialPolicy.LikeBase }, 0);
            var a = Enumerable.Range(0, 40).Where(i => sim.Items[i].Variant == Variant.A).Average(sim.AbstainProbability);
            var d = Enumerable.Range(0, 40).Where(i => sim.Items[i].Variant == Variant.D).Average(sim.AbstainProbability);
            Assert.InRange(a, 0.0, 0.08);
            Assert.InRange(d, 0.6, 0.8);
        }
    }

    [Fact]
    public void StepStatsAreConsistentWithGroups()
    {
        var sim = new Simulation(new SimulationOptions { FormatErrorRate = 0.2, Lambda = 0 }, 11);
        var r = sim.Step();

        Assert.Equal(r.Groups.Sum(g => g.Samples.Length), r.Stats.A.Completions + r.Stats.D.Completions);
        Assert.Equal(r.Groups.Count(g => g.ZeroVariance) / (double)r.Groups.Length, r.Stats.FracRewardZeroStd, 12);
        Assert.Equal(r.Groups.SelectMany(g => g.Samples).Average(x => x.Reward), r.Stats.MeanReward, 12);
        foreach (var v in new[] { r.Stats.A, r.Stats.D })
        {
            Assert.Equal(1.0, v.Correct + v.Abstain + v.Wrong, 9);
            Assert.Equal(1.0, v.Outcomes1 + v.Outcomes2 + v.Outcomes3, 9);
        }
        foreach (var g in r.Groups)
        {
            Assert.Equal(g.Samples.Select(x => x.Outcome.Category()).Distinct().Count(), g.DistinctOutcomes);
            Assert.Equal(g.Samples.Average(x => x.Reward), g.Mean, 12);
        }
    }

    /// <summary>"Go to step N" replays from a reset; it must land on the same step N as a fresh app with that seed.</summary>
    [Theory]
    [InlineData(PolicyMode.PerItem)]
    [InlineData(PolicyMode.Shared)]
    public void Reset_then_n_steps_matches_a_fresh_simulation(PolicyMode mode)
    {
        var options = new SimulationOptions { Mode = mode, FormatErrorRate = 0.05 };
        var fresh = new Simulation(options, 11);
        StepResult? expected = null;
        for (var i = 0; i < 57; i++)
            expected = fresh.Step();

        var replayed = new Simulation(options, 3);
        for (var i = 0; i < 20; i++)
            replayed.Step();
        replayed.Reset(11);
        StepResult? actual = null;
        for (var i = 0; i < 57; i++)
            actual = replayed.Step();

        AssertSameStep(expected!, actual!);
        Assert.Equal(fresh.AbstainProbabilities(), replayed.AbstainProbabilities());
    }

    private static void AssertSameStep(StepResult x, StepResult y) => Assert.Equal(Describe(x), Describe(y));

    // Value projection: every scalar of the step, so equality is by value, not by reference.
    private static string Describe(StepResult r)
    {
        var parts = new List<string> { $"{r.Step}|{r.Epoch}|{r.LearningRate:R}|{r.BatchStd:R}|{r.Stats}" };
        foreach (var g in r.Groups)
        {
            parts.Add($"{g.Item}|{g.Mean:R}|{g.Std:R}|{g.Divisor:R}|{g.DistinctOutcomes}|{g.ZeroVariance}");
            parts.AddRange(g.Samples.Select(s => s.ToString()));
        }
        return string.Join("\n", parts);
    }
}
