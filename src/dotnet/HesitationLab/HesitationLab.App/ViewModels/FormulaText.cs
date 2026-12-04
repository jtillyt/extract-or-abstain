namespace HesitationLab.App.ViewModels;

/// <summary>Static text for the formula panel: the update rule, the C# that implements it, the Python it mirrors.</summary>
public static class FormulaText
{
    public const string Update = """
        One step (TRL GRPO, our config: loss_type "dapo", beta 0, one gradient step per batch)

        reward     r = +1 correct,  0 abstain ("ANSWER: NOT STATED"),  −λ wrong or non-answer

        advantage  A = (r − mean of its group of G) / div
                   div = 1                                   scale none  (Dr. GRPO)
                       = stdev(group rewards, n−1) + 1e-4    scale group
                       = stdev(all K·G rewards, n−1) + 1e-4  scale batch
                   all rewards equal  →  A = 0 (the eps keeps it from being NaN)

        policy     π_i(abstain) = σ(θ_i)
                   per-item: one θ_i per item;  shared: θ_i = w·feature_i + b

        gradient   ∂ log π(abstain) / ∂θ_i = 1 − σ(θ_i)
                   ∂ log π(answer)  / ∂θ_i = −σ(θ_i)
                   shared: ∂/∂w = ∂/∂θ_i · feature_i,  ∂/∂b = ∂/∂θ_i

        update     θ += lr_t · (1 / (K·G)) · Σ A · ∂ log π(action) / ∂θ
                   (on-policy: importance ratio 1, clipping inert; dapo averages over all K·G completions)

        lr_t       = peak · t / 5 for steps t = 1..5, then peak   (constant_with_warmup, warmup 5)

        threshold  answering is worth P·1 + (1−P)·(−λ) = P − λ(1−P),
                   abstaining is worth 0, so answer iff P > λ / (1 + λ)
                   λ = 0 → t = 0,  λ = 1 → t = .50,  λ = 3 → t = .75
        """;

    public const string CSharp = """
        // HesitationLab.Core/Rewards.cs
        public static double Of(Outcome outcome, double lambda)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(lambda);
            if (outcome == Outcome.Correct)
                return 1.0;
            if (outcome == Outcome.Abstain)
                return 0.0;
            return -lambda;
        }

        // HesitationLab.Core/Advantages.cs
        public const double Eps = 1e-4;

        public static double[] Compute(IReadOnlyList<double> rewards, int groupSize, Scaling scaling)
        {
            ...
            var batchStd = all.Length > 1 ? SampleStd(all) : 0.0;
            for (var start = 0; start < all.Length; start += groupSize)
            {
                var group = all.AsSpan(start, groupSize);
                var mean = Mean(group);
                var div = Divisor(scaling, group, batchStd);
                for (var i = 0; i < groupSize; i++)
                    result[start + i] = (group[i] - mean) / div;
            }
            return result;
        }

        public static double Divisor(Scaling scaling, ReadOnlySpan<double> group, double batchStd) => scaling switch
        {
            Scaling.None => 1.0,
            Scaling.Group => SampleStd(group) + Eps,
            Scaling.Batch => batchStd + Eps,
        };

        // HesitationLab.Core/Simulation.cs, Step()
        var dLogPi = actions[s] == Choice.Abstain ? 1.0 - pAbstain[p] : -pAbstain[p];
        var term = adv[s] * dLogPi;
        _gradTheta[item.Index] += term;      // per-item
        gradW += term * item.Feature;        // shared
        gradB += term;
        ...
        var scale = lr / n;                  // n = K·G
        _theta[i] += scale * _gradTheta[i];  // or _w += scale * gradW; _b += scale * gradB;
        """;

    public const string Python = """"
        # src/extract/reward.py
        def reward(grade: Grade, lam: float) -> float:
            """+1 correct, 0 NOT STATED, -lam for everything else."""
            # safety catch
            if lam < 0:
                raise ValueError("lam must be non-negative")

            if grade.outcome == CORRECT:
                return 1.0
            elif grade.outcome == ABSTAIN:
                return 0.0

            return -float(lam)


        # src/extract/advantage.py
        GROUP = 8
        EPS = 1e-4

        def step_advantages(rewards: list[float], scale: str) -> list[float]:
            batch_std = statistics.stdev(rewards) if len(rewards) > 1 else 0.0
            out = []
            for i in range(0, len(rewards), GROUP):
                group = rewards[i : i + GROUP]
                mean = statistics.fmean(group)
                if scale == "group":
                    div = statistics.stdev(group) + EPS
                elif scale == "batch":
                    div = batch_std + EPS
                elif scale == "none":
                    div = 1.0
                out.extend((r - mean) / div for r in group)
            return out


        # src/extract/train.py (GRPOConfig)
        learning_rate=args.lr,            # 1e-6 / 3e-6 on the 4B model
        warmup_steps=args.warmup,         # 5
        lr_scheduler_type="constant_with_warmup",
        num_generations=G,                # 8
        scale_rewards=args.scale,         # batch / group / none
        loss_type="dapo",
        beta=0.0,                         # no KL penalty, no reference model
        """";
}
