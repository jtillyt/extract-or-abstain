namespace HesitationLab.Core;

/// <summary>
/// TRL's GRPO advantage, exactly as src/extract/advantage.py step_advantages:
/// A = (r − group mean) / div, div = 1 (none), group sample std + 1e-4 (group), or batch sample std + 1e-4 (batch).
/// Rewards are laid out as consecutive groups of <c>groupSize</c>, as TRL lays out a batch.
/// </summary>
public static class Advantages
{
    /// <summary>TRL's eps: a zero-variance group gives A = 0, not NaN.</summary>
    public const double Eps = 1e-4;

    public static double[] Compute(IReadOnlyList<double> rewards, int groupSize, Scaling scaling)
    {
        ArgumentNullException.ThrowIfNull(rewards);
        ArgumentOutOfRangeException.ThrowIfLessThan(groupSize, 1);
        if (rewards.Count % groupSize != 0)
            throw new ArgumentException($"{rewards.Count} rewards is not a multiple of {groupSize}", nameof(rewards));

        var all = rewards as double[] ?? rewards.ToArray();
        var batchStd = all.Length > 1 ? SampleStd(all) : 0.0;
        var result = new double[all.Length];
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

    /// <summary>What one group's advantages are divided by under <paramref name="scaling"/>.</summary>
    public static double Divisor(Scaling scaling, ReadOnlySpan<double> group, double batchStd) => scaling switch
    {
        Scaling.None => 1.0,
        Scaling.Group => SampleStd(group) + Eps,
        Scaling.Batch => batchStd + Eps,
        _ => throw new ArgumentOutOfRangeException(nameof(scaling), scaling, null),
    };

    /// <summary>Mean, exact when every value is equal (as Python's fmean), so equal rewards give A = 0 exactly.</summary>
    public static double Mean(ReadOnlySpan<double> values)
    {
        if (values.Length == 0)
            return double.NaN;
        var allEqual = true;
        var sum = 0.0;
        foreach (var v in values)
        {
            sum += v;
            allEqual &= v == values[0];
        }
        return allEqual ? values[0] : sum / values.Length;
    }

    /// <summary>Sample standard deviation with n − 1 (Python's statistics.stdev); 0 for fewer than two values.</summary>
    public static double SampleStd(ReadOnlySpan<double> values)
    {
        if (values.Length < 2)
            return 0.0;
        var mean = Mean(values);
        var ss = 0.0;
        foreach (var v in values)
            ss += (v - mean) * (v - mean);
        return Math.Sqrt(ss / (values.Length - 1));
    }
}
