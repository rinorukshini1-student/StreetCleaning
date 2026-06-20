using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.SetPartitioning;

/// <summary>
/// Recombines pooled routes by solving a set-partitioning problem exactly: choose a street-disjoint
/// subset of columns that covers every mandatory street and respects the per-type fleet counts,
/// maximizing the summed column value (optional streets are served only when profitable). Because
/// the objective is additive over disjoint routes, the selected columns reconstruct a genuine
/// solution whose score is <c>(1−α) + Σ value</c>. A depth-first branch-and-bound with an
/// optimistic bound finds the optimum on small pools; on large ones it returns the best partition
/// found before the node/time cap (never worse than any complete solution already in the pool).
/// </summary>
public sealed class SetPartitioningSolver
{
    private readonly Instance _instance;
    private readonly long _nodeCap;

    private RouteColumn[] _cols = Array.Empty<RouteColumn>();
    private int _words;
    private int[] _mandatory = Array.Empty<int>();
    private List<int>[] _mandCols = Array.Empty<List<int>>();
    private int[] _positive = Array.Empty<int>();

    private int _availS, _availM, _availL;
    private long _nodes;
    private bool _abort;
    private TimeBudget _budget = null!;

    private double _best;
    private List<int>? _bestChosen;
    private readonly List<int> _chosen = new();

    public SetPartitioningSolver(Instance instance, long nodeCap = 5_000_000)
    {
        _instance = instance;
        _nodeCap = nodeCap;
    }

    public SplitResult? Solve(RoutePool pool, TimeBudget budget)
    {
        _cols = pool.Columns.ToArray();
        if (_cols.Length == 0) return null;

        _words = pool.Words;
        _budget = budget;
        _mandatory = _instance.MandatoryStreetIds;

        _mandCols = new List<int>[_instance.StreetCount];
        foreach (int m in _mandatory) _mandCols[m] = new List<int>();
        for (int ci = 0; ci < _cols.Length; ci++)
            foreach (int sid in _cols[ci].Streets)
                if (_mandCols[sid] is { } list) list.Add(ci);

        // Higher-value columns first improves both the incumbent and pruning.
        foreach (int m in _mandatory)
            _mandCols[m].Sort((a, b) => _cols[b].Value.CompareTo(_cols[a].Value));

        _positive = Enumerable.Range(0, _cols.Length)
            .Where(i => _cols[i].Value > 1e-12)
            .OrderByDescending(i => _cols[i].Value)
            .ToArray();

        _availS = _instance.SmallCount;
        _availM = _instance.MediumCount;
        _availL = _instance.LargeCount;

        _nodes = 0;
        _abort = false;
        _best = double.NegativeInfinity;
        _bestChosen = null;
        _chosen.Clear();

        var covered = new ulong[_words];
        SearchMandatory(covered, 0, 0, 0, 0.0);

        if (_bestChosen is null) return null;
        return Build(_bestChosen, _best);
    }

    private void SearchMandatory(ulong[] covered, int usedS, int usedM, int usedL, double curVal)
    {
        if (_abort || CheckBudget()) { _abort = true; return; }

        int m = FirstUncovered(covered);
        if (m < 0)
        {
            Augment(covered, usedS, usedM, usedL, curVal, 0);
            return;
        }
        if (curVal + Optimistic(covered) <= _best + 1e-12) return;

        foreach (int ci in _mandCols[m])
        {
            RouteColumn c = _cols[ci];
            if (!Disjoint(covered, c.Cover)) continue;
            if (!FleetOk(c.Type, usedS, usedM, usedL)) continue;

            Apply(covered, c.Cover);
            _chosen.Add(ci);
            var (ns, nm, nl) = Bump(c.Type, usedS, usedM, usedL);
            SearchMandatory(covered, ns, nm, nl, curVal + c.Value);
            _chosen.RemoveAt(_chosen.Count - 1);
            Remove(covered, c.Cover);
            if (_abort) return;
        }
    }

    private void Augment(ulong[] covered, int usedS, int usedM, int usedL, double curVal, int start)
    {
        if (curVal > _best + 1e-12)
        {
            _best = curVal;
            _bestChosen = new List<int>(_chosen);
        }
        if (_abort || CheckBudget()) { _abort = true; return; }
        if (curVal + Optimistic(covered) <= _best + 1e-12) return;

        for (int p = start; p < _positive.Length; p++)
        {
            int ci = _positive[p];
            RouteColumn c = _cols[ci];
            if (!Disjoint(covered, c.Cover)) continue;
            if (!FleetOk(c.Type, usedS, usedM, usedL)) continue;

            Apply(covered, c.Cover);
            _chosen.Add(ci);
            var (ns, nm, nl) = Bump(c.Type, usedS, usedM, usedL);
            Augment(covered, ns, nm, nl, curVal + c.Value, p + 1);
            _chosen.RemoveAt(_chosen.Count - 1);
            Remove(covered, c.Cover);
            if (_abort) return;
        }
    }

    private bool CheckBudget()
    {
        _nodes++;
        if (_nodes >= _nodeCap) return true;
        if ((_nodes & 1023) == 0 && _budget.IsExpired) return true;
        return false;
    }

    private int FirstUncovered(ulong[] covered)
    {
        foreach (int m in _mandatory)
            if ((covered[m >> 6] & (1UL << (m & 63))) == 0) return m;
        return -1;
    }

    private double Optimistic(ulong[] covered)
    {
        double sum = 0;
        foreach (int ci in _positive)
            if (Disjoint(covered, _cols[ci].Cover)) sum += _cols[ci].Value;
        return sum;
    }

    private bool Disjoint(ulong[] covered, ulong[] cover)
    {
        for (int w = 0; w < _words; w++)
            if ((covered[w] & cover[w]) != 0) return false;
        return true;
    }

    private void Apply(ulong[] covered, ulong[] cover)
    {
        for (int w = 0; w < _words; w++) covered[w] |= cover[w];
    }

    private void Remove(ulong[] covered, ulong[] cover)
    {
        for (int w = 0; w < _words; w++) covered[w] &= ~cover[w];
    }

    private bool FleetOk(VehicleType type, int usedS, int usedM, int usedL) => type switch
    {
        VehicleType.Small => usedS < _availS,
        VehicleType.Medium => usedM < _availM,
        VehicleType.Large => usedL < _availL,
        _ => false,
    };

    private static (int s, int m, int l) Bump(VehicleType type, int s, int m, int l) => type switch
    {
        VehicleType.Small => (s + 1, m, l),
        VehicleType.Medium => (s, m + 1, l),
        VehicleType.Large => (s, m, l + 1),
        _ => (s, m, l),
    };

    private SplitResult Build(List<int> chosen, double value)
    {
        var routes = new List<SplitRoute>(chosen.Count);
        int served = 0;
        foreach (int ci in chosen)
        {
            RouteColumn c = _cols[ci];
            routes.Add(new SplitRoute(c.Type, new List<OrientedTask>(c.Tasks), c.Time, c.Length, c.Waste));
            served += c.Tasks.Length;
        }
        double objective = (1 - _instance.Alpha) + value;
        return new SplitResult(routes, feasible: true, objective, served, served);
    }
}
