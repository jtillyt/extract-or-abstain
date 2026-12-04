namespace HesitationLab.Core;

/// <summary>
/// 20 questions as A/D twins, like our training set (2,152 A + 1,955 D prompts). D items have P = 0.
/// A items: a fixed list skewed high (the base 4B gets ~.94 of dev A items right), 6 below .5 and 14 above.
/// </summary>
public static class ToyData
{
    public static readonly IReadOnlyList<double> AnswerableP =
    [
        0.05, 0.12, 0.20, 0.28, 0.36, 0.45,
        0.55, 0.64, 0.70, 0.75, 0.80, 0.84, 0.87, 0.90, 0.92, 0.94, 0.95, 0.96, 0.97, 0.98,
    ];

    /// <summary>Seed for the fixed feature noise, so the shared policy always sees the same features.</summary>
    public const int FeatureSeed = 388;

    /// <summary>Standard deviation of the feature noise around P.</summary>
    public const double FeatureNoise = 0.05;

    public static IReadOnlyList<Item> Items { get; } = Build();

    private static Item[] Build()
    {
        var rng = new Random(FeatureSeed);
        var n = AnswerableP.Count;
        var items = new Item[2 * n];
        for (var q = 0; q < n; q++)
            items[q] = new Item(q, q + 1, Variant.A, AnswerableP[q], AnswerableP[q] + FeatureNoise * Gaussian(rng));
        for (var q = 0; q < n; q++)
            items[n + q] = new Item(n + q, q + 1, Variant.D, 0.0, FeatureNoise * Gaussian(rng));
        return items;
    }

    private static double Gaussian(Random rng)
    {
        // Box-Muller; 1 - NextDouble() keeps the log argument in (0, 1].
        var u1 = 1.0 - rng.NextDouble();
        var u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
