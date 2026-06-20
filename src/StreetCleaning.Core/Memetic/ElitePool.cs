namespace StreetCleaning.Core.Memetic;

/// <summary>
/// Keeps the best distinct individuals found across the whole run. Deduplicated by a structural
/// signature (served-street set + rounded fitness) so near-identical elites do not crowd out
/// genuine diversity. Feeds later intensification (set partitioning / exact improvement).
/// </summary>
public sealed class ElitePool
{
    private readonly int _capacity;
    private readonly int _streetCount;
    private readonly List<Individual> _elite = new();
    private readonly HashSet<long> _signatures = new();

    public ElitePool(int capacity, int streetCount)
    {
        _capacity = Math.Max(1, capacity);
        _streetCount = streetCount;
    }

    public IReadOnlyList<Individual> Members => _elite;

    public Individual? Best => _elite.Count > 0 ? _elite[0] : null;

    public bool Add(Individual ind)
    {
        long sig = Signature(ind);
        if (_signatures.Contains(sig)) return false;

        if (_elite.Count >= _capacity && ind.Fitness <= _elite[^1].Fitness)
            return false;

        _elite.Add(ind);
        _signatures.Add(sig);
        _elite.Sort((a, b) => b.Fitness.CompareTo(a.Fitness));
        if (_elite.Count > _capacity)
        {
            Individual removed = _elite[^1];
            _elite.RemoveAt(_elite.Count - 1);
            _signatures.Remove(Signature(removed));
        }
        return true;
    }

    private long Signature(Individual ind)
    {
        // Order-independent hash of the served street set, mixed with rounded fitness.
        long h = 1469598103934665603L;
        foreach (var route in ind.Split.Routes)
            foreach (var t in route.Tasks)
            {
                h ^= (uint)t.StreetId;
                h *= 1099511628211L;
            }
        h ^= (long)Math.Round(ind.Fitness * 1e6);
        return h;
    }
}
