using StreetCleaning.Core.Infrastructure;

namespace StreetCleaning.Core.Memetic;

/// <summary>
/// A diversity-aware population (HGS-style). Survivor selection uses a biased fitness that
/// blends the objective rank with a diversity rank (mean broken-pairs distance to the nearest
/// neighbours), so the search keeps high-quality yet structurally varied individuals and avoids
/// premature convergence.
/// </summary>
public sealed class Population
{
    private readonly SolverConfig _cfg;
    private readonly int _streetCount;
    private readonly Rng _rng;
    private readonly List<Individual> _members = new();

    public Population(SolverConfig cfg, int streetCount, Rng rng)
    {
        _cfg = cfg;
        _streetCount = streetCount;
        _rng = rng;
    }

    public IReadOnlyList<Individual> Members => _members;

    public int Count => _members.Count;

    public Individual Best { get; private set; } = null!;

    public void Add(Individual ind)
    {
        _members.Add(ind);
        if (Best is null || ind.Fitness > Best.Fitness) Best = ind;
    }

    /// <summary>Trims to the configured population size, keeping the best biased-fitness members.</summary>
    public void SurvivorSelection(int targetSize)
    {
        if (_members.Count <= targetSize) return;
        RecomputeBiasedFitness();
        // Lower biased fitness is better; drop the worst.
        _members.Sort((a, b) => a.BiasedFitness.CompareTo(b.BiasedFitness));
        _members.RemoveRange(targetSize, _members.Count - targetSize);
    }

    public void RecomputeBiasedFitness()
    {
        int n = _members.Count;
        if (n == 0) return;

        // Fitness rank: 0 = best (highest objective).
        var byFitness = _members.Select((ind, idx) => (ind, idx)).ToList();
        byFitness.Sort((x, y) => y.ind.Fitness.CompareTo(x.ind.Fitness));
        var fitnessRank = new double[n];
        for (int r = 0; r < n; r++) fitnessRank[byFitness[r].idx] = r;

        // Diversity: mean distance to the k nearest neighbours (higher = more diverse).
        int k = Math.Min(_cfg.DiversityNeighbors, Math.Max(1, n - 1));
        var meanDist = new double[n];
        for (int i = 0; i < n; i++)
        {
            var dists = new List<double>(n - 1);
            for (int j = 0; j < n; j++)
                if (j != i) dists.Add(TourDistance.BrokenPairs(_members[i], _members[j], _streetCount));
            dists.Sort();
            double sum = 0;
            int take = Math.Min(k, dists.Count);
            for (int t = 0; t < take; t++) sum += dists[t];
            meanDist[i] = take == 0 ? 0 : sum / take;
        }

        // Diversity rank: 0 = most diverse (largest mean distance).
        var byDiversity = Enumerable.Range(0, n).ToList();
        byDiversity.Sort((x, y) => meanDist[y].CompareTo(meanDist[x]));
        var diversityRank = new double[n];
        for (int r = 0; r < n; r++) diversityRank[byDiversity[r]] = r;

        double eliteFraction = Math.Clamp(_cfg.SurvivorEliteFraction, 0.0, 1.0);
        double diversityWeight = 1.0 - eliteFraction;
        for (int i = 0; i < n; i++)
            _members[i].BiasedFitness = fitnessRank[i] + diversityWeight * diversityRank[i];
    }

    /// <summary>Binary tournament on biased fitness (lower wins). Recompute beforehand.</summary>
    public Individual SelectParent()
    {
        Individual a = _members[_rng.Next(_members.Count)];
        Individual b = _members[_rng.Next(_members.Count)];
        return a.BiasedFitness <= b.BiasedFitness ? a : b;
    }

    public void Replace(IEnumerable<Individual> individuals)
    {
        _members.Clear();
        foreach (var ind in individuals) Add(ind);
    }
}
