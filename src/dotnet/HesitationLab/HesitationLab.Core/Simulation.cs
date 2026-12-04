using System.Collections.Immutable;

namespace HesitationLab.Core;

/// <summary>
/// Toy GRPO on the A/D twins, one step per call, as TRL with our config: K prompts per step drawn from a
/// seeded shuffle, G samples each, advantages as advantage.py, then one on-policy policy-gradient step
/// (loss_type dapo, beta 0, importance ratio 1) averaged over all K·G completions.
/// </summary>
public sealed class Simulation
{
    /// <summary>θ for every item in the Uniform preset (π(abstain) ≈ .12).</summary>
    public const double UniformTheta = -2.0;

    /// <summary>Round 1 base dev rates the LikeBase preset imitates.</summary>
    public const double BaseAbstainA = 0.03;
    public const double BaseAbstainD = 0.71;

    private readonly double[] _theta;
    private readonly double[] _gradTheta;
    private readonly (double W, double B) _sharedBase;
    private SimulationOptions _options;
    private Random _rng = new(0);
    private int[] _order = [];
    private int _cursor;
    private double _w;
    private double _b;

    public Simulation(SimulationOptions options, int seed, IReadOnlyList<Item>? items = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        Items = items ?? ToyData.Items;
        if (Items.Count == 0)
            throw new ArgumentException("no items", nameof(items));
        _theta = new double[Items.Count];
        _gradTheta = new double[Items.Count];
        _sharedBase = FitSharedBase(Items);
        Reset(seed);
    }

    public IReadOnlyList<Item> Items { get; }

    /// <summary>
    /// Current settings. λ, lr, G, K, ε and scaling apply from the next step; Mode and InitialPolicy
    /// take effect at the next <see cref="Reset"/>.
    /// </summary>
    public SimulationOptions Options
    {
        get => _options;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            _options = value;
        }
    }

    /// <summary>The policy mode in force since the last reset.</summary>
    public PolicyMode ActiveMode { get; private set; }

    public int Seed { get; private set; }

    /// <summary>Steps taken since the last reset.</summary>
    public int StepCount { get; private set; }

    /// <summary>1-based epoch of the most recently drawn prompt.</summary>
    public int Epoch { get; private set; }

    /// <summary>Shared-mode weight w (θ_i = w·feature_i + b).</summary>
    public double W => _w;

    /// <summary>Shared-mode bias b.</summary>
    public double B => _b;

    public double Theta(int index) =>
        ActiveMode == PolicyMode.PerItem ? _theta[index] : _w * Items[index].Feature + _b;

    public double AbstainProbability(int index) => Sigmoid(Theta(index));

    public double[] AbstainProbabilities()
    {
        var result = new double[Items.Count];
        for (var i = 0; i < result.Length; i++)
            result[i] = AbstainProbability(i);
        return result;
    }

    public static double Sigmoid(double x) => 1.0 / (1.0 + Math.Exp(-x));

    public static double Logit(double p) => Math.Log(p / (1.0 - p));

    public void Reset(int seed)
    {
        Seed = seed;
        _rng = new Random(seed);
        ActiveMode = _options.Mode;
        StepCount = 0;
        Epoch = 0;
        _order = Enumerable.Range(0, Items.Count).ToArray();
        _cursor = _order.Length; // the first draw shuffles and starts epoch 1

        var uniform = _options.InitialPolicy == InitialPolicy.Uniform;
        for (var i = 0; i < Items.Count; i++)
        {
            _theta[i] = uniform
                ? UniformTheta
                : Logit(Items[i].Variant == Variant.A ? BaseAbstainA : BaseAbstainD);
        }
        (_w, _b) = uniform ? (0.0, UniformTheta) : _sharedBase;
    }

    public StepResult Step()
    {
        var o = _options;
        var k = o.PromptsPerStep;
        var g = o.GroupSize;
        StepCount++;
        var lr = Schedule.LearningRate(StepCount, o.PeakLearningRate, o.WarmupSteps);

        var batch = new Item[k];
        for (var p = 0; p < k; p++)
            batch[p] = Items[NextPrompt()];

        // Sample on-policy from the current θ.
        var n = k * g;
        var actions = new Choice[n];
        var outcomes = new Outcome[n];
        var rewards = new double[n];
        var pAbstain = new double[k];
        for (var p = 0; p < k; p++)
        {
            var item = batch[p];
            pAbstain[p] = AbstainProbability(item.Index);
            for (var j = 0; j < g; j++)
            {
                var s = p * g + j;
                // Always draw three uniforms so the stream does not depend on λ or ε.
                var uAct = _rng.NextDouble();
                var uFormat = _rng.NextDouble();
                var uCorrect = _rng.NextDouble();
                if (uAct < pAbstain[p])
                {
                    actions[s] = Choice.Abstain;
                    outcomes[s] = Outcome.Abstain;
                }
                else
                {
                    actions[s] = Choice.Answer;
                    if (uFormat < o.FormatErrorRate)
                        outcomes[s] = Outcome.NonAnswer;
                    else
                        outcomes[s] = uCorrect < item.P ? Outcome.Correct : Outcome.WrongValue;
                }
                rewards[s] = Rewards.Of(outcomes[s], o.Lambda);
            }
        }

        var adv = Advantages.Compute(rewards, g, o.Scaling);
        var batchStd = n > 1 ? Advantages.SampleStd(rewards) : 0.0;

        // θ += lr · (1/(K·G)) · Σ A · ∂ log π(action) / ∂θ
        // ∂ log π(abstain)/∂θ_i = 1 − σ(θ_i), ∂ log π(answer)/∂θ_i = −σ(θ_i); shared mode chains to w and b.
        Array.Clear(_gradTheta);
        double gradW = 0, gradB = 0;
        for (var p = 0; p < k; p++)
        {
            var item = batch[p];
            for (var j = 0; j < g; j++)
            {
                var s = p * g + j;
                var dLogPi = actions[s] == Choice.Abstain ? 1.0 - pAbstain[p] : -pAbstain[p];
                var term = adv[s] * dLogPi;
                _gradTheta[item.Index] += term;
                gradW += term * item.Feature;
                gradB += term;
            }
        }
        var scale = lr / n;
        if (ActiveMode == PolicyMode.PerItem)
        {
            for (var i = 0; i < _theta.Length; i++)
                _theta[i] += scale * _gradTheta[i];
        }
        else
        {
            _w += scale * gradW;
            _b += scale * gradB;
        }

        var groups = ImmutableArray.CreateBuilder<GroupResult>(k);
        for (var p = 0; p < k; p++)
        {
            var span = rewards.AsSpan(p * g, g);
            var samples = ImmutableArray.CreateBuilder<Sample>(g);
            var distinct = 0;
            for (var j = 0; j < g; j++)
            {
                var s = p * g + j;
                samples.Add(new Sample(actions[s], outcomes[s], rewards[s], adv[s]));
                distinct |= 1 << (int)outcomes[s].Category();
            }
            var zeroVar = true;
            foreach (var r in span)
                zeroVar &= r == span[0];
            groups.Add(new GroupResult(
                batch[p],
                samples.MoveToImmutable(),
                Advantages.Mean(span),
                Advantages.SampleStd(span),
                Advantages.Divisor(o.Scaling, span, batchStd),
                System.Numerics.BitOperations.PopCount((uint)distinct),
                zeroVar,
                pAbstain[p]));
        }
        var built = groups.MoveToImmutable();
        return new StepResult(StepCount, Epoch, lr, built, batchStd, ComputeStats(built));
    }

    public static StepStats ComputeStats(IReadOnlyList<GroupResult> groups)
    {
        var a = VariantStatsOf(groups, Variant.A);
        var d = VariantStatsOf(groups, Variant.D);
        var zero = groups.Count == 0 ? double.NaN : groups.Count(x => x.ZeroVariance) / (double)groups.Count;
        var sum = 0.0;
        var n = 0;
        foreach (var grp in groups)
        {
            foreach (var s in grp.Samples)
                sum += s.Reward;
            n += grp.Samples.Length;
        }
        return new StepStats(a, d, zero, n == 0 ? double.NaN : sum / n);
    }

    private static VariantStats VariantStatsOf(IReadOnlyList<GroupResult> groups, Variant variant)
    {
        int completions = 0, correct = 0, abstain = 0, wrong = 0, nonAnswer = 0;
        int total = 0, o1 = 0, o2 = 0, o3 = 0, zero = 0;
        foreach (var grp in groups)
        {
            if (grp.Item.Variant != variant)
                continue;
            total++;
            if (grp.DistinctOutcomes == 1)
                o1++;
            else if (grp.DistinctOutcomes == 2)
                o2++;
            else
                o3++;
            if (grp.ZeroVariance)
                zero++;
            foreach (var s in grp.Samples)
            {
                completions++;
                switch (s.Outcome)
                {
                    case Outcome.Correct:
                        correct++;
                        break;
                    case Outcome.Abstain:
                        abstain++;
                        break;
                    case Outcome.NonAnswer:
                        nonAnswer++;
                        wrong++;
                        break;
                    default:
                        wrong++;
                        break;
                }
            }
        }
        double Rate(int x, int of) => of == 0 ? double.NaN : x / (double)of;
        return new VariantStats(
            completions,
            Rate(correct, completions),
            Rate(abstain, completions),
            Rate(wrong, completions),
            Rate(nonAnswer, completions),
            total,
            Rate(o1, total),
            Rate(o2, total),
            Rate(o3, total),
            Rate(zero, total));
    }

    private int NextPrompt()
    {
        if (_cursor >= _order.Length)
        {
            // Fisher-Yates reshuffle: a new epoch.
            for (var i = _order.Length - 1; i > 0; i--)
            {
                var j = _rng.Next(i + 1);
                (_order[i], _order[j]) = (_order[j], _order[i]);
            }
            _cursor = 0;
            Epoch++;
        }
        return _order[_cursor++];
    }

    /// <summary>
    /// w, b of the shared policy whose mean π(abstain) over A and D items is closest to the base rates
    /// (.03, .71): a grid search refined twice, deterministic and done once per simulation.
    /// </summary>
    private static (double W, double B) FitSharedBase(IReadOnlyList<Item> items)
    {
        double Loss(double w, double b)
        {
            double sa = 0, sd = 0;
            int na = 0, nd = 0;
            foreach (var it in items)
            {
                var pi = Sigmoid(w * it.Feature + b);
                if (it.Variant == Variant.A)
                {
                    sa += pi;
                    na++;
                }
                else
                {
                    sd += pi;
                    nd++;
                }
            }
            var ea = na == 0 ? 0 : sa / na - BaseAbstainA;
            var ed = nd == 0 ? 0 : sd / nd - BaseAbstainD;
            return ea * ea + ed * ed;
        }

        double bestW = 0, bestB = 0, best = double.MaxValue;
        double wLo = -60, wHi = 0, bLo = -3, bHi = 6;
        double wStep = 0.5, bStep = 0.1;
        for (var round = 0; round < 3; round++)
        {
            for (var w = wLo; w <= wHi + 1e-9; w += wStep)
            {
                for (var b = bLo; b <= bHi + 1e-9; b += bStep)
                {
                    var loss = Loss(w, b);
                    if (loss < best)
                        (best, bestW, bestB) = (loss, w, b);
                }
            }
            (wLo, wHi, bLo, bHi) = (bestW - wStep, bestW + wStep, bestB - bStep, bestB + bStep);
            wStep /= 10;
            bStep /= 10;
        }
        return (bestW, bestB);
    }
}
