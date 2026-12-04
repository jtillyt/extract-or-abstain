using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HesitationLab.Core;

/// <summary>
/// The group inspector as Markdown ("Copy as Markdown"): the samples with r and A, the λ = 1 vs λ = 3 box, and
/// every formula pair as a section with display math ($$ … $$, centred). Colours are rewritten from XamlMath's
/// <c>\color[HTML]{hex}{…}</c> to <c>\textcolor{#hex}{…}</c>, which KaTeX and MathJax render. The light-theme
/// palette is used, since the paste usually lands on a light page.
/// </summary>
public static partial class GroupMarkdown
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Build(GroupResult group, StepResult step, SimulationOptions options, PolicyMode mode)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(options);

        var item = group.Item;
        var scaling = options.Scaling switch
        {
            Scaling.None => "none (divisor 1)",
            Scaling.Group => "group (std n−1 + 1e-4)",
            _ => "batch (one std n−1 for the step + 1e-4)",
        };
        var sb = new StringBuilder();
        sb.Append(Inv, $"## Group inspector: {item.Label} ({item.Variant}, P = {item.P:0.00}), step {step.Step}\n\n");
        sb.Append(Inv, $"λ = {options.Lambda:0.0##}, scaling {scaling}, G = {group.Samples.Length}, K = {step.Groups.Length}, ");
        sb.Append(Inv, $"lr this step = {step.LearningRate:0.0###}, policy {(mode == PolicyMode.PerItem ? "per-item logits" : "shared w·feature + b")}, ");
        sb.Append(Inv, $"π(abstain) the samples were drawn with = {group.AbstainProbability:0.0000}\n\n");

        sb.Append("### Samples\n\n");
        sb.Append("| # | outcome | r | A |\n|---:|---|---:|---:|\n");
        for (var j = 0; j < group.Samples.Length; j++)
        {
            var s = group.Samples[j];
            sb.Append(Inv, $"| {j + 1} | {OutcomeName(s.Outcome)} | {Fixed(s.Reward)} | {Fixed(s.Advantage)} |\n");
        }
        sb.Append(Inv, $"\nmean {Plain(group.Mean)}, std (n−1) {Plain(group.Std)}, divisor {Plain(group.Divisor)}, ");
        sb.Append(Inv, $"batch std {Plain(step.BatchStd)}, {group.DistinctOutcomes} distinct outcome(s)\n\n");

        var cmp = LambdaComparison.Build(group, step, options.Scaling);
        var text = LambdaComparison.Explain(cmp, options.Scaling, options.Lambda);
        sb.Append("### λ = 1 vs λ = 3\n\n");
        sb.Append("**").Append(text.Heading).Append("**\n\n");
        sb.Append("| outcome (reward λ=1 / λ=3) × samples | A at λ = 1 | A at λ = 3 | change |\n|---|---:|---:|---:|\n");
        foreach (var r in cmp.Rows)
            sb.Append(Inv, $"| {LambdaComparison.RowLabel(r)} | {Fixed(r.AtLow)} | {Fixed(r.AtHigh)} | {Fixed(r.Difference)} |\n");
        sb.Append('\n').Append(string.Join(" ", text.Lines)).Append("\n\n");

        sb.Append("### Formulas\n\n");
        sb.Append("$$\n").Append(ToKatex(GroupFormulas.Legend(FormulaColors.Light))).Append("\n$$\n\n");
        foreach (var p in GroupFormulas.Build(group, step, options, mode, FormulaColors.Light))
        {
            sb.Append("#### ").Append(p.Title).Append('\n');
            foreach (var line in new[] { p.Symbolic }.Concat(p.Numeric))
                sb.Append("\n$$\n").Append(ToKatex(line)).Append("\n$$\n");
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd() + "\n";
    }

    /// <summary><c>\color[HTML]{hex}{body}</c> → <c>\textcolor{#hex}{body}</c>; everything else unchanged.</summary>
    public static string ToKatex(string latex) => XamlMathColor().Replace(latex, @"\textcolor{#$1}");

    public static string OutcomeName(Outcome o) => o switch
    {
        Outcome.Correct => "correct",
        Outcome.Abstain => "abstain",
        Outcome.WrongValue => "wrong",
        _ => "non-answer",
    };

    /// <summary>Four decimals with a sign, "0" for (near) zero.</summary>
    public static string Fixed(double v) =>
        Math.Abs(v) < 5e-10 ? "0" : v.ToString("+0.0000;-0.0000", Inv);

    /// <summary>Four decimals, no plus sign.</summary>
    public static string Plain(double v) => v.ToString("0.0000", Inv);

    [GeneratedRegex(@"\\color\[HTML\]\{([0-9A-Fa-f]{6})\}")]
    private static partial Regex XamlMathColor();
}
