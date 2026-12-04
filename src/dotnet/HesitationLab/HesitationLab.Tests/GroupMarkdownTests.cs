using HesitationLab.Core;

namespace HesitationLab.Tests;

public class GroupMarkdownTests
{
    private static (GroupResult Group, StepResult Step, SimulationOptions Options) Stepped(Scaling scaling = Scaling.Group)
    {
        var options = new SimulationOptions { PromptsPerStep = 40, Scaling = scaling };
        var sim = new Simulation(options, 0);
        StepResult last = sim.Step();
        last = sim.Step();
        return (last.Groups.First(g => g.Item.Index == 0), last, options);
    }

    [Fact]
    public void Header_names_the_item_and_the_step()
    {
        var (group, step, options) = Stepped();

        var md = GroupMarkdown.Build(group, step, options, PolicyMode.PerItem);

        Assert.StartsWith($"## Group inspector: {group.Item.Label}", md);
        Assert.Contains($"step {step.Step}", md);
    }

    [Fact]
    public void Samples_table_has_every_sample_with_its_reward_and_advantage()
    {
        var (group, step, options) = Stepped();

        var md = GroupMarkdown.Build(group, step, options, PolicyMode.PerItem);

        Assert.Contains("### Samples", md);
        Assert.Contains("| # | outcome | r | A |", md);
        for (var j = 0; j < group.Samples.Length; j++)
        {
            var s = group.Samples[j];
            Assert.Contains($"| {j + 1} | {GroupMarkdown.OutcomeName(s.Outcome)} | {GroupMarkdown.Fixed(s.Reward)} | {GroupMarkdown.Fixed(s.Advantage)} |", md);
        }
    }

    [Fact]
    public void Every_formula_gets_a_section_with_display_math_in_order()
    {
        var (group, step, options) = Stepped();
        var pairs = GroupFormulas.Build(group, step, options, PolicyMode.PerItem, FormulaColors.Light);

        var md = GroupMarkdown.Build(group, step, options, PolicyMode.PerItem);

        var at = md.IndexOf("### Formulas", StringComparison.Ordinal);
        Assert.True(at > 0);
        foreach (var p in pairs)
        {
            var title = md.IndexOf($"#### {p.Title}\n", at, StringComparison.Ordinal);
            Assert.True(title > at, $"missing or out of order: {p.Title}");
            at = title;
            foreach (var line in new[] { p.Symbolic }.Concat(p.Numeric))
            {
                var math = md.IndexOf("$$\n" + GroupMarkdown.ToKatex(line) + "\n$$", at, StringComparison.Ordinal);
                Assert.True(math > at, $"missing math under {p.Title}");
                at = math;
            }
        }
    }

    [Fact]
    public void Colours_use_textcolor_that_KaTeX_understands()
    {
        var (group, step, options) = Stepped();

        var md = GroupMarkdown.Build(group, step, options, PolicyMode.PerItem);

        Assert.DoesNotContain(@"\color[HTML]", md);
        Assert.Contains(@"\textcolor{#", md);
    }

    [Fact]
    public void ToKatex_rewrites_the_colour_command_only()
    {
        Assert.Equal(@"\mu = \textcolor{#BF8700}{-0.125}", GroupMarkdown.ToKatex(@"\mu = \color[HTML]{BF8700}{-0.125}"));
    }

    [Theory]
    [InlineData(Scaling.None)]
    [InlineData(Scaling.Group)]
    [InlineData(Scaling.Batch)]
    public void Lambda_comparison_section_matches_the_box(Scaling scaling)
    {
        var (group, step, options) = Stepped(scaling);
        var cmp = LambdaComparison.Build(group, step, scaling);
        var text = LambdaComparison.Explain(cmp, scaling, options.Lambda);

        var md = GroupMarkdown.Build(group, step, options, PolicyMode.PerItem);

        Assert.Contains("### λ = 1 vs λ = 3", md);
        Assert.Contains(text.Heading, md);
        foreach (var r in cmp.Rows)
            Assert.Contains($"| {LambdaComparison.RowLabel(r)} | {GroupMarkdown.Fixed(r.AtLow)} | {GroupMarkdown.Fixed(r.AtHigh)} | {GroupMarkdown.Fixed(r.Difference)} |", md);
    }
}
