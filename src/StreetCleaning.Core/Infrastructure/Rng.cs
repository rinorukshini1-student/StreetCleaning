namespace StreetCleaning.Core.Infrastructure;

/// <summary>
/// A seeded pseudo-random generator wrapper. Using an explicit instance per island/thread
/// (never a shared static) guarantees deterministic, reproducible runs for a fixed seed and
/// worker count, as required by the specification.
/// </summary>
public sealed class Rng
{
    private readonly Random _random;

    public Rng(int seed)
    {
        Seed = seed;
        _random = new Random(seed);
    }

    public int Seed { get; }

    public int Next(int maxExclusive) => _random.Next(maxExclusive);

    public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

    public double NextDouble() => _random.NextDouble();

    public bool NextBool(double probability = 0.5) => _random.NextDouble() < probability;

    /// <summary>In-place Fisher–Yates shuffle.</summary>
    public void Shuffle<T>(IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    /// <summary>Selects an index proportional to non-negative weights (roulette wheel).</summary>
    public int WeightedPick(IReadOnlyList<double> weights)
    {
        double total = 0;
        for (int i = 0; i < weights.Count; i++) total += weights[i];
        if (total <= 0) return _random.Next(weights.Count);

        double r = _random.NextDouble() * total;
        for (int i = 0; i < weights.Count; i++)
        {
            r -= weights[i];
            if (r <= 0) return i;
        }
        return weights.Count - 1;
    }

    /// <summary>Derives an independent child generator (for spawning island seeds).</summary>
    public Rng Fork() => new(_random.Next());
}
