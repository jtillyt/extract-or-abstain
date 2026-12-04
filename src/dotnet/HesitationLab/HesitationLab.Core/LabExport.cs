using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HesitationLab.Core;

/// <summary>
/// The "Copy for Claude" snapshot: settings, the selected item's last-step group, the last step's stats and
/// the whole policy, as JSON. Numbers are rounded to 6 decimals; NaN (a variant absent from the step) is null.
/// </summary>
public static partial class LabExport
{
    /// <summary>Bump when the app's behaviour changes, so a pasted snapshot says which version made it.</summary>
    public const string AppVersion = "2026-11-15c";

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        // Keep π, θ, λ and the like readable instead of \uXXXX escapes.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <param name="sim">The simulation after <paramref name="last"/> (its θ is the policy after the update).</param>
    /// <param name="last">The most recent step, or null before the first step.</param>
    /// <param name="lastOptions">The options that step ran with (the current options before any step).</param>
    /// <param name="selectedIndex">Item shown in the group inspector.</param>
    /// <param name="note">The user's own line: what they expected and what surprised them.</param>
    public static string ToJson(Simulation sim, StepResult? last, SimulationOptions lastOptions, int selectedIndex, string? note)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(lastOptions);
        ArgumentOutOfRangeException.ThrowIfNegative(selectedIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(selectedIndex, sim.Items.Count);

        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, WriterOptions))
        {
            w.WriteStartObject();
            w.WriteString("app", AppVersion);
            w.WriteString("note", string.IsNullOrWhiteSpace(note) ? "" : note.Trim());

            w.WriteStartObject("settings");
            WriteOptions(w, lastOptions);
            w.WriteString("policy", sim.ActiveMode == PolicyMode.PerItem ? "perItem" : "shared");
            if (sim.ActiveMode == PolicyMode.Shared)
            {
                Num(w, "w", sim.W);
                Num(w, "b", sim.B);
            }
            w.WriteNumber("seed", sim.Seed);
            w.WriteNumber("step", last?.Step ?? 0);
            w.WriteNumber("epoch", last?.Epoch ?? 0);
            if (last is not null)
                Num(w, "lrThisStep", last.LearningRate);
            w.WriteEndObject();

            if (sim.Options != lastOptions)
            {
                // λ, lr, G, K, ε and scaling were changed after the step; they apply from the next one.
                w.WriteStartObject("pendingSettings");
                WriteOptions(w, sim.Options);
                w.WriteEndObject();
            }

            WriteGroup(w, sim, last, lastOptions, selectedIndex);
            WriteLastStep(w, last);

            w.WriteStartArray("policy");
            for (var i = 0; i < sim.Items.Count; i++)
            {
                var it = sim.Items[i];
                w.WriteStartObject();
                w.WriteString("item", it.Label);
                Num(w, "P", it.P);
                if (sim.ActiveMode == PolicyMode.Shared)
                    Num(w, "feature", it.Feature);
                Num(w, "theta", sim.Theta(i));
                Num(w, "piAbstain", sim.AbstainProbability(i));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return CollapseFlatObjects(Encoding.UTF8.GetString(stream.ToArray()));
    }

    /// <summary>Puts each array element that is a flat object (a sample, a policy row) on one line.</summary>
    private static string CollapseFlatObjects(string json) =>
        FlatObject().Replace(json, m =>
        {
            var fields = m.Groups[2].Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return m.Groups[1].Value + "{ " + string.Join(" ", fields) + " }";
        });

    [GeneratedRegex(@"(?m)^([ ]*)\{\r?\n([^{}\[\]]*?)\r?\n\s*\}")]
    private static partial Regex FlatObject();

    private static void WriteOptions(Utf8JsonWriter w, SimulationOptions o)
    {
        Num(w, "lambda", o.Lambda);
        w.WriteString("scaling", o.Scaling switch
        {
            Scaling.None => "none",
            Scaling.Group => "group",
            _ => "batch",
        });
        w.WriteNumber("G", o.GroupSize);
        w.WriteNumber("K", o.PromptsPerStep);
        Num(w, "peakLr", o.PeakLearningRate);
        w.WriteNumber("warmupSteps", o.WarmupSteps);
        w.WriteString("schedule", "linear warm-up, then constant");
        Num(w, "formatErrorRate", o.FormatErrorRate);
        w.WriteString("init", o.InitialPolicy == InitialPolicy.Uniform
            ? "uniform(theta=-2)"
            : "likeBase(A abstain .03, D abstain .71)");
        w.WriteString("update", "theta += lr_t/(K*G) * sum A*dlogpi/dtheta (dapo, beta 0, one on-policy step)");
    }

    private static void WriteGroup(Utf8JsonWriter w, Simulation sim, StepResult? last, SimulationOptions o, int index)
    {
        var item = sim.Items[index];
        var matches = last?.Groups.Where(g => g.Item.Index == index).ToArray() ?? [];
        w.WriteStartObject("group");
        w.WriteString("item", item.Label);
        w.WriteString("variant", item.Variant.ToString());
        Num(w, "P", item.P);
        w.WriteBoolean("inLastBatch", matches.Length > 0);
        if (matches.Length == 0)
        {
            Num(w, "thetaNow", sim.Theta(index));
            Num(w, "piAbstainNow", sim.AbstainProbability(index));
            w.WriteEndObject();
            return;
        }

        var g = matches[0];
        var pi = g.AbstainProbability;
        if (matches.Length > 1)
        {
            w.WriteNumber("occurrencesInBatch", matches.Length);
            w.WriteString("occurrencesNote", "the item was drawn more than once this step (epoch boundary); samples are from the first draw, thetaAfter includes all draws");
        }
        Num(w, "thetaBefore", Simulation.Logit(pi));
        Num(w, "piAbstainBefore", pi);
        Num(w, "thetaAfter", sim.Theta(index));
        Num(w, "piAbstainAfter", sim.AbstainProbability(index));
        w.WriteString("piNote", "Before = the policy the samples were drawn from; After = after this step's update");

        w.WriteStartArray("samples");
        var scoreSum = 0.0;
        foreach (var s in g.Samples)
        {
            var dLogPi = s.Action == Choice.Abstain ? 1 - pi : -pi;
            scoreSum += s.Advantage * dLogPi;
            w.WriteStartObject();
            w.WriteString("outcome", s.Outcome switch
            {
                Outcome.Correct => "correct",
                Outcome.Abstain => "abstain",
                Outcome.WrongValue => "wrong",
                _ => "nonAnswer",
            });
            Num(w, "r", s.Reward);
            Num(w, "A", s.Advantage);
            Num(w, "dlogpi", dLogPi);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        Num(w, "mean", g.Mean);
        Num(w, "std", g.Std);
        w.WriteString("stdKind", "n-1");
        Num(w, "eps", Advantages.Eps);
        Num(w, "divisor", g.Divisor);
        w.WriteString("divisorRule", o.Scaling switch
        {
            Scaling.None => "1 (scale none)",
            Scaling.Group => "group std (n-1) + eps",
            _ => "batch std (n-1, all K*G rewards) + eps",
        });
        Num(w, "batchStd", last!.BatchStd);
        w.WriteNumber("distinctOutcomes", g.DistinctOutcomes);
        w.WriteBoolean("zeroVariance", g.ZeroVariance);
        Num(w, "scoreSum", scoreSum);
        w.WriteString("scoreSumNote", "S = sum A*dlogpi over this group; per-item thetaAfter - thetaBefore = lr_t/(K*G) * S");
        w.WriteEndObject();
    }

    private static void WriteLastStep(Utf8JsonWriter w, StepResult? last)
    {
        if (last is null)
        {
            w.WriteNull("lastStep");
            return;
        }
        var st = last.Stats;
        w.WriteStartObject("lastStep");
        WriteVariant(w, "A", st.A);
        WriteVariant(w, "D", st.D);
        Num(w, "fracRewardZeroStd", st.FracRewardZeroStd);
        Num(w, "meanReward", st.MeanReward);
        Num(w, "batchStd", last.BatchStd);
        w.WriteEndObject();
    }

    private static void WriteVariant(Utf8JsonWriter w, string name, VariantStats v)
    {
        w.WriteStartObject(name);
        w.WriteNumber("completions", v.Completions);
        Num(w, "correct", v.Correct);
        Num(w, "abstain", v.Abstain);
        Num(w, "wrong", v.Wrong);
        Num(w, "nonAnswer", v.NonAnswer);
        w.WriteNumber("prompts", v.Groups);
        w.WriteStartObject("groups");
        Num(w, "one", v.Outcomes1);
        Num(w, "two", v.Outcomes2);
        Num(w, "three", v.Outcomes3);
        Num(w, "zeroVariance", v.ZeroVar);
        w.WriteEndObject();
        w.WriteEndObject();
    }

    private static void Num(Utf8JsonWriter w, string name, double value)
    {
        if (double.IsFinite(value))
            w.WriteNumber(name, Math.Round(value, 6));
        else
            w.WriteNull(name);
    }
}
