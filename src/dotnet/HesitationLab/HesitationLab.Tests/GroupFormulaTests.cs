using System.Collections.Immutable;
using AvaloniaMath.Parsers;
using HesitationLab.Core;

namespace HesitationLab.Tests;

public class GroupFormulaTests
{
    private static readonly FormulaColors Colors = FormulaColors.Light;

    public static TheoryData<Scaling> AllScalings => new() { Scaling.None, Scaling.Group, Scaling.Batch };

    /// <summary>
    /// A two-group step built by hand: group 0 is the one under test, group 1 only moves the batch std.
    /// Rewards, advantages and stats come from the same Core functions the simulation uses.
    /// </summary>
    private static (GroupResult Group, StepResult Step, SimulationOptions Options) MakeStep(
        Outcome[] outcomes, double lambda, Scaling scaling, double pi = 0.25, double lr = 2.0)
    {
        Outcome[] other = [Outcome.WrongValue, Outcome.WrongValue, Outcome.Correct, Outcome.Abstain,
            Outcome.Abstain, Outcome.Abstain, Outcome.Correct, Outcome.WrongValue];
        var g = outcomes.Length;
        Assert.Equal(other.Length, g);
        var all = outcomes.Concat(other).ToArray();
        var rewards = all.Select(o => Rewards.Of(o, lambda)).ToArray();
        var adv = Advantages.Compute(rewards, g, scaling);
        var batchStd = Advantages.SampleStd(rewards);
        var items = ToyData.Items;

        GroupResult Group(int p, double pAbstain)
        {
            var span = rewards.AsSpan(p * g, g);
            var samples = Enumerable.Range(p * g, g)
                .Select(s => new Sample(all[s] == Outcome.Abstain ? Choice.Abstain : Choice.Answer, all[s], rewards[s], adv[s]))
                .ToImmutableArray();
            var distinct = samples.Select(s => s.Outcome.Category()).Distinct().Count();
            var zeroVar = samples.All(s => s.Reward == samples[0].Reward);
            return new GroupResult(items[p], samples, Advantages.Mean(span), Advantages.SampleStd(span),
                Advantages.Divisor(scaling, span, batchStd), distinct, zeroVar, pAbstain);
        }

        var groups = ImmutableArray.Create(Group(0, pi), Group(1, 0.5));
        var step = new StepResult(7, 1, lr, groups, batchStd, Simulation.ComputeStats(groups));
        var options = new SimulationOptions { Lambda = lambda, Scaling = scaling, PeakLearningRate = lr };
        return (groups[0], step, options);
    }

    private static readonly Outcome[] FiveCorrectThreeAbstain =
        [Outcome.Correct, Outcome.Abstain, Outcome.Correct, Outcome.Correct, Outcome.Abstain,
         Outcome.Correct, Outcome.Abstain, Outcome.Correct];

    private static readonly Outcome[] Mixed =
        [Outcome.Correct, Outcome.WrongValue, Outcome.Abstain, Outcome.NonAnswer, Outcome.WrongValue,
         Outcome.Correct, Outcome.Abstain, Outcome.WrongValue];

    private static string Mu(string v) => GroupFormulas.Col(Colors.Mean, v);
    private static string Sig(string v) => GroupFormulas.Col(Colors.Sigma, v);

    private static FormulaPair Find(IReadOnlyList<FormulaPair> pairs, string titleStart) =>
        Assert.Single(pairs, p => p.Title.StartsWith(titleStart, StringComparison.Ordinal));

    [Theory]
    [MemberData(nameof(AllScalings))]
    public void NumbersMatchTheGroupResult(Scaling scaling)
    {
        var (group, step, options) = MakeStep(Mixed, 2.0, scaling);
        var pairs = GroupFormulas.Build(group, step, options, PolicyMode.PerItem, Colors);

        var mean = Find(pairs, "Group mean");
        Assert.EndsWith("= " + Mu(GroupFormulas.Num(group.Mean)), Assert.Single(mean.Numeric));

        var std = Find(pairs, "Sample std");
        Assert.EndsWith("= " + Sig(GroupFormulas.Num(group.Std)), Assert.Single(std.Numeric));

        var div = Find(pairs, "Divisor");
        var divLine = Assert.Single(div.Numeric);
        Assert.EndsWith(Sig(scaling == Scaling.None ? "1" : GroupFormulas.Fixed4(group.Divisor)), divLine);
        if (scaling == Scaling.Batch)
            Assert.Contains(Sig(GroupFormulas.Num(step.BatchStd)) + " + ", divLine);
        if (scaling == Scaling.Group)
            Assert.Contains(Sig(GroupFormulas.Num(group.Std)) + " + ", divLine);

        // One advantage line per outcome present, each with that outcome's advantage and count.
        var adv = Find(pairs, "Advantage");
        var present = group.Samples.Select(s => s.Outcome).Distinct().ToArray();
        Assert.Equal(present.Length, adv.Numeric.Count);
        foreach (var o in present)
        {
            var a = group.Samples.First(s => s.Outcome == o).Advantage;
            var n = group.Samples.Count(s => s.Outcome == o);
            Assert.Single(adv.Numeric, line =>
                line.Contains(GroupFormulas.Col(Colors.OfOutcome(o), "")[..^2], StringComparison.Ordinal)
                && line.Contains("= " + GroupFormulas.Signed(a) + @"\;\;\;(\times " + n + ")", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void FiveCorrectThreeAbstainGivesTheHandComputedNumbersUnderGroupScaling()
    {
        var (group, step, options) = MakeStep(FiveCorrectThreeAbstain, 1.0, Scaling.Group);
        var pairs = GroupFormulas.Build(group, step, options, PolicyMode.PerItem, Colors);

        // μ = 5/8, σ = sqrt((5·.375² + 3·.625²)/7) = sqrt(1.875/7) = .51755, d = σ + 1e-4.
        Assert.EndsWith(@"}{8} = " + Mu("0.625"), Find(pairs, "Group mean").Numeric[0]);
        Assert.Contains(@"5\cdot " + GroupFormulas.Col(Colors.Correct, "(+1)"), Find(pairs, "Group mean").Numeric[0]);
        Assert.Contains(@"3\cdot " + GroupFormulas.Col(Colors.Abstain, "0"), Find(pairs, "Group mean").Numeric[0]);
        Assert.EndsWith("= " + Sig("0.5175"), Find(pairs, "Sample std").Numeric[0]);
        Assert.EndsWith("= " + Sig("0.5176"), Find(pairs, "Divisor").Numeric[0]);

        // A = (1 − .625)/.51765 = +.7244, (0 − .625)/.51765 = −1.2074.
        var adv = Find(pairs, "Advantage").Numeric;
        Assert.Contains(adv, l => l.Contains(@"= +0.7244\;\;\;(\times 5)", StringComparison.Ordinal));
        Assert.Contains(adv, l => l.Contains(@"= -1.2074\;\;\;(\times 3)", StringComparison.Ordinal));
    }

    [Fact]
    public void NoneScalingDividesByOne()
    {
        var (group, step, options) = MakeStep(FiveCorrectThreeAbstain, 1.0, Scaling.None);
        var pairs = GroupFormulas.Build(group, step, options, PolicyMode.PerItem, Colors);

        Assert.Equal(1.0, group.Divisor);
        Assert.Equal(Sig("d") + " = " + Sig("1"), Find(pairs, "Divisor").Numeric[0]);
        var adv = Find(pairs, "Advantage").Numeric;
        Assert.Contains(adv, l => l.Contains(@"= +0.375\;\;\;(\times 5)", StringComparison.Ordinal));
        Assert.Contains(adv, l => l.Contains(@"= -0.625\;\;\;(\times 3)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(PolicyMode.PerItem)]
    [InlineData(PolicyMode.Shared)]
    public void UpdateLineMatchesTheSimulationsGradientTerm(PolicyMode mode)
    {
        const double pi = 0.25, lr = 2.0;
        var (group, step, options) = MakeStep(Mixed, 1.0, Scaling.Group, pi, lr);
        var pairs = GroupFormulas.Build(group, step, options, mode, Colors);

        // Σ_j A_j ∂log π(a_j)/∂θ_i, with 1 − π for abstain and −π for answer, as Simulation.Step.
        var sum = group.Samples.Sum(s => s.Advantage * (s.Action == Choice.Abstain ? 1 - pi : -pi));
        var scale = lr / (step.Groups.Length * group.Samples.Length);
        Assert.EndsWith("= " + GroupFormulas.Num(sum), Assert.Single(Find(pairs, "Sum over the group").Numeric));
        var update = Assert.Single(Find(pairs, "This group's").Numeric);
        Assert.Contains(GroupFormulas.Col(Colors.Eta, "2") + "}{2\\cdot 8}", update);
        if (mode == PolicyMode.PerItem)
        {
            Assert.EndsWith("= " + GroupFormulas.Num(scale * sum), update);
        }
        else
        {
            Assert.Contains("= " + GroupFormulas.Num(scale * group.Item.Feature * sum) + ",", update);
            Assert.EndsWith("= " + GroupFormulas.Num(scale * sum), update);
        }

        var score = Assert.Single(Find(pairs, "Score function").Numeric);
        Assert.Contains("1 - " + GroupFormulas.Col(Colors.Pi, "0.25") + " = 0.75", score);
    }

    [Fact]
    public void RewardLineShowsTheStepsLambda()
    {
        var (group, step, options) = MakeStep(Mixed, 2.5, Scaling.Group);
        var reward = Find(GroupFormulas.Build(group, step, options, PolicyMode.PerItem, Colors), "Reward");

        Assert.Contains(GroupFormulas.Col(Colors.Wrong, "-2.5"), reward.Numeric[0]);
        Assert.Contains(GroupFormulas.Col(Colors.Lambda, "2.5"), reward.Numeric[0]);
    }

    [Theory]
    [InlineData(0.625, "0.625")]
    [InlineData(-1.20743, "-1.2074")]
    [InlineData(1.0, "1")]
    [InlineData(0.0, "0")]
    [InlineData(1e-13, "0")]
    [InlineData(0.00012345, @"1.23\times 10^{-4}")]
    [InlineData(-0.000999999, @"-1\times 10^{-3}")]
    public void NumFormatsWithUpToFourDecimals(double v, string expected) =>
        Assert.Equal(expected, GroupFormulas.Num(v));

    [Fact]
    public void BadColourIsRejected()
    {
        var (group, step, options) = MakeStep(Mixed, 1.0, Scaling.Group);
        var colors = Colors with { Pi = "#0F7B6C" };

        Assert.Throws<ArgumentException>(() => GroupFormulas.Build(group, step, options, PolicyMode.PerItem, colors));
    }

    public static TheoryData<Outcome[], double, Scaling, PolicyMode> ParseCases()
    {
        var data = new TheoryData<Outcome[], double, Scaling, PolicyMode>();
        Outcome[] allWrong = [.. Enumerable.Repeat(Outcome.WrongValue, 8)];
        Outcome[] dGroup = [Outcome.Abstain, Outcome.WrongValue, Outcome.WrongValue, Outcome.Abstain,
            Outcome.NonAnswer, Outcome.WrongValue, Outcome.WrongValue, Outcome.WrongValue];
        foreach (var outcomes in new[] { FiveCorrectThreeAbstain, Mixed, allWrong, dGroup })
        {
            foreach (var lambda in new[] { 0.0, 1.0, 3.5 })
            {
                foreach (var scaling in new[] { Scaling.None, Scaling.Group, Scaling.Batch })
                {
                    foreach (var mode in new[] { PolicyMode.PerItem, PolicyMode.Shared })
                        data.Add(outcomes, lambda, scaling, mode);
                }
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(ParseCases))]
    public void EveryStringParsesWithXamlMath(Outcome[] outcomes, double lambda, Scaling scaling, PolicyMode mode)
    {
        var (group, step, options) = MakeStep(outcomes, lambda, scaling, pi: 0.000731);
        var pairs = GroupFormulas.Build(group, step, options, mode, Colors);

        Assert.Equal(8, pairs.Count);
        foreach (var latex in pairs.SelectMany(p => p.Numeric.Prepend(p.Symbolic)))
            AssertParses(latex);
    }

    [Fact]
    public void LegendParses() => AssertParses(GroupFormulas.Legend(Colors));

    [Fact]
    public void FormulasForARealRunParse()
    {
        foreach (var mode in new[] { PolicyMode.PerItem, PolicyMode.Shared })
        {
            var options = new SimulationOptions { Mode = mode, FormatErrorRate = 0.1, Lambda = 1.5 };
            var sim = new Simulation(options, 3);
            for (var i = 0; i < 20; i++)
            {
                var step = sim.Step();
                foreach (var group in step.Groups)
                {
                    foreach (var p in GroupFormulas.Build(group, step, options, mode, Colors))
                    {
                        foreach (var latex in p.Numeric.Prepend(p.Symbolic))
                            AssertParses(latex);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Parses as the app's FormulaBlock does. ASCII only, so every character has a glyph mapping when the box is
    /// built (the box needs Avalonia's font manager, which a unit test does not start).
    /// </summary>
    private static void AssertParses(string latex)
    {
        Assert.All(latex, ch => Assert.True(ch is >= ' ' and <= '~', $"non-ASCII or control char U+{(int)ch:X4} in {latex}"));
        var ex = Record.Exception(() => AvaloniaTeXFormulaParser.Instance.Parse(latex, null));
        Assert.True(ex is null, $"{ex?.Message}\n{latex}");
    }
}
