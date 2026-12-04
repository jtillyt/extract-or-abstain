namespace DataBuild;

/// <summary>
/// Whether a D item's gold can be computed from what is left: some signed sum of 1 to 7 values from one
/// table column of the D context (data rows only, value columns only) that, read with any scale word
/// (percent only for a percent gold), rounds to the gold at the gold's last written digit. A single
/// value never qualifies in practice, since the leak check has already dropped those items.
/// </summary>
public static class Derivable
{
    public const int MaxTerms = 7;

    public static bool Check(IReadOnlyList<IReadOnlyList<string>> table, Unit? removed, ParsedValue gold, string goldScale)
    {
        var goldUnit = Grader.UnitOf(gold, goldScale);
        var target = Math.Abs(gold.Number) * Numbers.Multipliers[goldUnit];
        var half = Grader.Step(gold.Digits, goldUnit) / 2m;
        var units = goldUnit == "percent" ? new[] { "percent" } : new[] { "", "thousand", "million", "billion" };
        var columns = table.Count == 0 ? 0 : table.Max(row => row.Count);

        for (var c = 1; c < columns; c++)
        {
            var values = new List<decimal>();
            for (var r = 1; r < table.Count; r++)
            {
                if (removed is Unit.Row row && row.Index == r)
                    continue;
                if (c >= table[r].Count)
                    continue;
                var value = Numbers.Parse(table[r][c]);
                if (value is not null && value.Number != 0)
                    values.Add(Math.Abs(value.Number));
            }
            if (values.Count == 0)
                continue;
            foreach (var unit in units)
            {
                var multiplier = Numbers.Multipliers[unit];
                if (SignedSubsetSumIn(values, (target - half) / multiplier, (target + half) / multiplier))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Meet in the middle: true if some sum of 1 to MaxTerms values, each added or subtracted, lies in
    /// [low, high]. Sums are symmetric under negation, so a positive interval is enough.
    /// </summary>
    public static bool SignedSubsetSumIn(IReadOnlyList<decimal> values, decimal low, decimal high)
    {
        var middle = values.Count / 2;
        var left = Sums(values.Take(middle).ToList());
        var right = Sums(values.Skip(middle).ToList());
        foreach (var list in right)
            list.Sort();
        for (var leftCount = 0; leftCount <= MaxTerms; leftCount++)
        foreach (var leftSum in left[leftCount])
        for (var rightCount = leftCount == 0 ? 1 : 0; leftCount + rightCount <= MaxTerms; rightCount++)
        {
            var sorted = right[rightCount];
            var index = LowerBound(sorted, low - leftSum);
            if (index < sorted.Count && sorted[index] <= high - leftSum)
                return true;
        }
        return false;
    }

    /// <summary>All signed sums of up to MaxTerms of the values, grouped by how many terms they use.</summary>
    private static List<decimal>[] Sums(IReadOnlyList<decimal> values)
    {
        var sums = Enumerable.Range(0, MaxTerms + 1).Select(_ => new List<decimal>()).ToArray();
        void Walk(int index, int count, decimal sum)
        {
            if (index == values.Count)
            {
                sums[count].Add(sum);
                return;
            }
            Walk(index + 1, count, sum);
            if (count == MaxTerms)
                return;
            Walk(index + 1, count + 1, sum + values[index]);
            Walk(index + 1, count + 1, sum - values[index]);
        }
        Walk(0, 0, 0m);
        return sums;
    }

    private static int LowerBound(List<decimal> sorted, decimal value)
    {
        int low = 0, high = sorted.Count;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (sorted[mid] < value)
                low = mid + 1;
            else
                high = mid;
        }
        return low;
    }
}
