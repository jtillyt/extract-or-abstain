using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HesitationLab.Core;

/// <summary>
/// Colours for the inspector's formulas, each as six hex digits (RRGGBB, no '#'), the form XamlMath's
/// <c>\color[HTML]{...}</c> takes. Outcome colours tint reward values; the rest give each symbol one colour
/// that its number shares.
/// </summary>
public sealed record FormulaColors(
    string Correct,
    string Abstain,
    string Wrong,
    string NonAnswer,
    string Mean,
    string Sigma,
    string Eps,
    string Lambda,
    string Eta,
    string Pi)
{
    /// <summary>The light-theme palette (App.axaml), used until the view supplies the active theme's colours.</summary>
    public static FormulaColors Light { get; } =
        new("1A7F37", "0969DA", "CF222E", "BC4C00", "BF8700", "8250DF", "6A737D", "BF3989", "4D7C0F", "0F7B6C");

    public void Validate()
    {
        foreach (var (name, hex) in new[]
        {
            (nameof(Correct), Correct), (nameof(Abstain), Abstain), (nameof(Wrong), Wrong),
            (nameof(NonAnswer), NonAnswer), (nameof(Mean), Mean), (nameof(Sigma), Sigma), (nameof(Eps), Eps),
            (nameof(Lambda), Lambda), (nameof(Eta), Eta), (nameof(Pi), Pi),
        })
        {
            if (hex is null || !Regex.IsMatch(hex, "^[0-9A-Fa-f]{6}$"))
                throw new ArgumentException($"{name} must be six hex digits (RRGGBB), got '{hex}'", name);
        }
    }

    public string OfOutcome(Outcome outcome) => outcome switch
    {
        Outcome.Correct => Correct,
        Outcome.Abstain => Abstain,
        Outcome.WrongValue => Wrong,
        _ => NonAnswer,
    };
}

/// <summary>One formula: a heading, the symbolic LaTeX line, and one or more lines with the numbers substituted.</summary>
public sealed record FormulaPair(string Title, string Symbolic, IReadOnlyList<string> Numeric);

/// <summary>
/// Builds the group inspector's formulas as LaTeX for XamlMath (AvaloniaMath's FormulaBlock): the group mean,
/// sample std, divisor, advantages, score function, this group's share of the update, and the reward. Pure
/// string building, no UI types. Only commands XamlMath 2.1 parses are used (no \quad, \operatorname, cases),
/// and the strings are ASCII so every character has a glyph mapping; '-' renders as a proper minus in math mode.
/// </summary>
public static class GroupFormulas
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Spacing between parts of one line (XamlMath has no \quad).</summary>
    private const string Gap = @"\;\;\;";

    private static readonly Outcome[] OutcomeOrder =
        [Outcome.Correct, Outcome.Abstain, Outcome.WrongValue, Outcome.NonAnswer];

    /// <param name="group">The selected item's group from <paramref name="step"/>.</param>
    /// <param name="step">The step the group came from (lr, batch std, K).</param>
    /// <param name="options">The options that step ran with (λ, scaling).</param>
    /// <param name="mode">Per-item logits or the shared w·feature + b policy.</param>
    /// <param name="colors">Theme colours, six hex digits each.</param>
    public static IReadOnlyList<FormulaPair> Build(GroupResult group, StepResult step, SimulationOptions options,
        PolicyMode mode, FormulaColors colors)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(colors);
        colors.Validate();
        if (group.Samples.IsDefaultOrEmpty)
            throw new ArgumentException("group has no samples", nameof(group));

        var c = colors;
        var g = group.Samples.Length;
        var k = step.Groups.Length;
        var counts = new int[4];
        var rewardOf = new double[4];
        var advantageOf = new double[4];
        foreach (var s in group.Samples)
        {
            counts[(int)s.Outcome]++;
            rewardOf[(int)s.Outcome] = s.Reward;
            advantageOf[(int)s.Outcome] = s.Advantage;
        }
        var present = OutcomeOrder.Where(o => counts[(int)o] > 0).ToArray();

        string Mu(string body) => Col(c.Mean, body);
        string Sig(string body) => Col(c.Sigma, body);
        string Ep(string body) => Col(c.Eps, body);
        string Pi(string body) => Col(c.Pi, body);
        string Eta(string body) => Col(c.Eta, body);
        string Lam(string body) => Col(c.Lambda, body);
        string R(Outcome o, string body) => Col(c.OfOutcome(o), body);
        string Times(int n) => n == 1 ? "" : n.ToString(Inv) + @"\cdot ";
        // Before a parenthesis a count needs no dot, which keeps the long lines narrower.
        string Count(int n) => n == 1 ? "" : n.ToString(Inv) + @"\,";

        var pairs = new List<FormulaPair>();
        var muText = Num(group.Mean);
        var muInner = muText.StartsWith('-') ? $"({muText})" : muText;

        // 1. Group mean.
        var meanTerms = string.Join(" + ", present.Select(o => Times(counts[(int)o]) + R(o, RewardTerm(rewardOf[(int)o]))));
        pairs.Add(new FormulaPair(
            "Group mean",
            $@"{Mu(@"\mu")} = \frac{{1}}{{G}}\sum_{{j=1}}^{{G}} r_j",
            [$@"{Mu(@"\mu")} = \frac{{{meanTerms}}}{{{g}}} = {Mu(muText)}"]));

        // 2. Sample std (n − 1).
        var stdTerms = string.Join(" + ", present.Select(o =>
            Count(counts[(int)o]) + $"({R(o, Num(rewardOf[(int)o]))} - {Mu(muInner)})^2"));
        pairs.Add(new FormulaPair(
            "Sample std (n − 1)",
            $@"{Sig(@"\sigma")} = \sqrt{{\frac{{1}}{{G-1}}\sum_{{j=1}}^{{G}}\left(r_j - {Mu(@"\mu")}\right)^2}}",
            [$@"{Sig(@"\sigma")} = \sqrt{{\frac{{{stdTerms}}}{{{g - 1}}}}} = {Sig(Num(group.Std))}"]));

        // 3. Divisor for the step's scaling mode.
        var epsSym = $@"{Ep(@"\varepsilon")} = {Ep("10^{-4}")}";
        var divText = options.Scaling == Scaling.None ? "1" : Fixed4(group.Divisor);
        pairs.Add(options.Scaling switch
        {
            Scaling.None => new FormulaPair(
                "Divisor, scale none (Dr. GRPO)",
                $@"{Sig("d")} = 1",
                [$@"{Sig("d")} = {Sig("1")}"]),
            Scaling.Group => new FormulaPair(
                "Divisor, scale group",
                $@"{Sig("d")} = {Sig(@"\sigma")} + {Ep(@"\varepsilon")},{Gap}{epsSym}",
                [$@"{Sig("d")} = {Sig(Num(group.Std))} + {Ep("10^{-4}")} = {Sig(divText)}"]),
            _ => new FormulaPair(
                "Divisor, scale batch (std of all K·G rewards in the step)",
                $@"{Sig("d")} = {Sig(@"\sigma_{\text{batch}}")} + {Ep(@"\varepsilon")},{Gap}{epsSym}",
                [$@"{Sig("d")} = {Sig(Num(step.BatchStd))} + {Ep("10^{-4}")} = {Sig(divText)}"]),
        });

        // 4. Advantage, one numbers line per outcome present (same outcome, same advantage).
        pairs.Add(new FormulaPair(
            "Advantage",
            $@"A_j = \frac{{r_j - {Mu(@"\mu")}}}{{{Sig("d")}}}",
            present.Select(o =>
                $@"A_{{{R(o, $@"\mathrm{{{OutcomeName(o)}}}")}}} = \frac{{{R(o, Num(rewardOf[(int)o]))} - {Mu(muInner)}}}{{{Sig(divText)}}} = {Signed(advantageOf[(int)o])}{Gap}(\times {counts[(int)o]})")
                .ToArray()));

        // 5. Score function at the π the samples were drawn with.
        var pi = group.AbstainProbability;
        var piText = Num(pi);
        pairs.Add(new FormulaPair(
            "Score function (π = π(abstain) the samples were drawn with)",
            $@"\frac{{\partial\log\pi(\mathrm{{abstain}})}}{{\partial\theta_i}} = 1 - {Pi(@"\pi")},{Gap}\frac{{\partial\log\pi(\mathrm{{answer}})}}{{\partial\theta_i}} = -{Pi(@"\pi")}",
            [$@"1 - {Pi(piText)} = {Num(1 - pi)},{Gap}-{Pi(piText)} = {Num(-pi)}"]));

        // 6. This group's share of the update.
        double ScoreOf(Outcome o) => o == Outcome.Abstain ? 1 - pi : -pi;
        var sum = 0.0;
        foreach (var s in group.Samples)
            sum += s.Advantage * (s.Action == Choice.Abstain ? 1 - pi : -pi);
        var sumTerms = string.Join(" + ", present.Select(o =>
            $"{Count(counts[(int)o])}({Signed(advantageOf[(int)o])})({Num(ScoreOf(o))})"));
        pairs.Add(new FormulaPair(
            "Sum over the group of advantage times score",
            @"S = \sum_{j=1}^{G} A_j\,\frac{\partial\log\pi(a_j)}{\partial\theta_i}",
            [$"S = {sumTerms} = {Num(sum)}"]));

        var lr = step.LearningRate;
        var rate = $@"\frac{{{Eta(Num(lr))}}}{{{k}\cdot {g}}}";
        var rateSym = $@"\frac{{{Eta(@"\eta_t")}}}{{K\cdot G}}";
        var sumNum = Num(sum).StartsWith('-') ? $"({Num(sum)})" : Num(sum);
        var scale = lr / (k * g);
        if (mode == PolicyMode.PerItem)
        {
            pairs.Add(new FormulaPair(
                $"This group's contribution to the update (step {step.Step}, K = {k}, G = {g})",
                $@"\Delta\theta_i = {rateSym}\, S",
                [$@"\Delta\theta_i = {rate}\cdot {sumNum} = {Num(scale * sum)}"]));
        }
        else
        {
            var f = group.Item.Feature;
            pairs.Add(new FormulaPair(
                $"This group's share of the update to w and b (θ_i = w·f_i + b, so ∂/∂w = f_i·∂/∂θ_i; the step adds up all K = {k} groups)",
                $@"\Delta w = {rateSym}\, f_i\, S,{Gap}\Delta b = {rateSym}\, S",
                [$@"\Delta w = {rate}\cdot {Num(f)}\cdot {sumNum} = {Num(scale * f * sum)},{Gap}\Delta b = {rate}\cdot {sumNum} = {Num(scale * sum)}"]));
        }

        // 7. Reward, as a reference.
        var lambda = options.Lambda;
        pairs.Add(new FormulaPair(
            $"Reward (λ of step {step.Step})",
            $@"r = {R(Outcome.Correct, "+1")}\;\text{{correct}},{Gap}{R(Outcome.Abstain, "0")}\;\text{{abstain}},{Gap}{R(Outcome.WrongValue, "-" + Lam(@"\lambda"))}\;\text{{wrong or non-answer}}",
            [$@"r = {R(Outcome.Correct, "+1")},{Gap}{R(Outcome.Abstain, "0")},{Gap}{R(Outcome.WrongValue, Num(-lambda))}{Gap}({Lam(@"\lambda")} = {Lam(Num(lambda))})"]));

        return pairs;
    }

    /// <summary>A one-line key: each coloured symbol and what it stands for.</summary>
    public static string Legend(FormulaColors colors)
    {
        ArgumentNullException.ThrowIfNull(colors);
        colors.Validate();
        var sb = new StringBuilder();
        void Part(string hex, string sym, string what)
        {
            if (sb.Length > 0)
                sb.Append(Gap);
            sb.Append(Col(hex, sym)).Append(@"\;\text{").Append(what).Append('}');
        }
        Part(colors.Correct, "+1", "correct");
        Part(colors.Abstain, "0", "abstain");
        Part(colors.Wrong, @"-\lambda", "wrong");
        Part(colors.NonAnswer, @"-\lambda", "non-answer");
        return sb.ToString();
    }

    /// <summary><c>\color[HTML]{hex}{body}</c>.</summary>
    public static string Col(string hex, string body) => $@"\color[HTML]{{{hex}}}{{{body}}}";

    /// <summary>Up to four decimals, invariant culture; tiny values as a power of ten. "0" for (near) zero.</summary>
    public static string Num(double v)
    {
        if (double.IsNaN(v))
            return @"\text{NaN}";
        if (Math.Abs(v) < 5e-12)
            return "0";
        var a = Math.Abs(v);
        if (a < 0.001)
        {
            var exp = (int)Math.Floor(Math.Log10(a));
            var mant = a / Math.Pow(10, exp);
            if (mant >= 9.995)
            {
                mant /= 10;
                exp++;
            }
            return (v < 0 ? "-" : "") + mant.ToString("0.##", Inv) + @"\times 10^{" + exp.ToString(Inv) + "}";
        }
        var s = a.ToString("0.####", Inv);
        if (s == "0")
            return "0";
        return (v < 0 ? "-" : "") + s;
    }

    /// <summary>Four fixed decimals, as the inspector shows the divisor (so σ + 10⁻⁴ visibly differs from σ).</summary>
    public static string Fixed4(double v) =>
        v is > 0 and < 0.001 ? Num(v) : (v < 0 ? "-" : "") + Math.Abs(v).ToString("0.0000", Inv);

    /// <summary><see cref="Num"/> with an explicit '+' on positive values.</summary>
    public static string Signed(double v)
    {
        var s = Num(v);
        return s == "0" || s.StartsWith('-') ? s : "+" + s;
    }

    /// <summary>A reward as a summand: (+1), 0, (-1), (-2.5).</summary>
    private static string RewardTerm(double r)
    {
        var s = Signed(r);
        return s == "0" ? "0" : $"({s})";
    }

    private static string OutcomeName(Outcome o) => o switch
    {
        Outcome.Correct => "correct",
        Outcome.Abstain => "abstain",
        Outcome.WrongValue => "wrong",
        _ => "non{-}answer", // braces keep the hyphen from becoming a spaced minus
    };
}
