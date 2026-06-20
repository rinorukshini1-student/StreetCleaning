using StreetCleaning.Core.Model;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.SetPartitioning;

/// <summary>
/// One column of the set-partitioning model: a concrete, time-feasible vehicle route together with
/// the streets it cleans (as a bitset) and its additive objective value. The global score of a
/// street-disjoint set of routes is <c>(1−α) + Σ value</c>, which is exactly why columns can be
/// recombined by set partitioning.
/// </summary>
public sealed class RouteColumn
{
    public RouteColumn(VehicleType type, OrientedTask[] tasks, ulong[] cover, int[] streets,
        double value, double length, double waste, long time)
    {
        Type = type;
        Tasks = tasks;
        Cover = cover;
        Streets = streets;
        Value = value;
        Length = length;
        Waste = waste;
        Time = time;
    }

    public VehicleType Type { get; }
    public OrientedTask[] Tasks { get; }
    public ulong[] Cover { get; }
    public int[] Streets { get; }
    public double Value { get; }
    public double Length { get; }
    public double Waste { get; }
    public long Time { get; }
}

/// <summary>
/// A deduplicated pool of route columns harvested from elite/feasible solutions during the search.
/// Columns with the same vehicle type and street set are collapsed to the highest-value variant.
/// The pool is the column set fed to <see cref="SetPartitioningSolver"/>.
/// </summary>
public sealed class RoutePool
{
    private readonly Instance _instance;
    private readonly int _words;
    private readonly double _covCoeff;
    private readonly double _wasteCoeff;
    private readonly int _limit;
    private readonly Dictionary<string, RouteColumn> _byKey = new();

    public RoutePool(Instance instance, int limit)
    {
        _instance = instance;
        _words = (instance.StreetCount + 63) / 64;
        _covCoeff = instance.LMax > 0 ? instance.Alpha / instance.LMax : 0;
        _wasteCoeff = instance.WMax > 0 ? (1 - instance.Alpha) / instance.WMax : 0;
        _limit = Math.Max(1, limit);
    }

    public int Count => _byKey.Count;

    public int Words => _words;

    public IReadOnlyCollection<RouteColumn> Columns => _byKey.Values;

    public void AddSolution(SplitResult split)
    {
        foreach (SplitRoute r in split.Routes) AddRoute(r);
    }

    public void AddRoute(SplitRoute route)
    {
        if (route.Tasks.Count == 0) return;

        var cover = new ulong[_words];
        var streets = new int[route.Tasks.Count];
        for (int i = 0; i < route.Tasks.Count; i++)
        {
            int sid = route.Tasks[i].StreetId;
            streets[i] = sid;
            cover[sid >> 6] |= 1UL << (sid & 63);
        }
        Array.Sort(streets);

        double value = route.Length * _covCoeff - route.Waste * _wasteCoeff;
        string key = Key(route.Type, streets);

        if (_byKey.TryGetValue(key, out RouteColumn? existing) && existing.Value >= value - 1e-12)
            return;

        _byKey[key] = new RouteColumn(route.Type, route.Tasks.ToArray(), cover, streets,
            value, route.Length, route.Waste, route.Time);

        if (_byKey.Count > _limit * 2) Trim();
    }

    private void Trim()
    {
        var ordered = _byKey.OrderByDescending(kv => kv.Value.Value).Take(_limit).ToList();
        _byKey.Clear();
        foreach (var kv in ordered) _byKey[kv.Key] = kv.Value;
    }

    private static string Key(VehicleType type, int[] sortedStreets) =>
        $"{(int)type}:{string.Join(',', sortedStreets)}";
}
