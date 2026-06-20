using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Construction;

/// <summary>
/// Low-level sequencing utilities shared by the Giant Tour generators and the Split-feasibility
/// repair: orientation-aware nearest-neighbour chaining and capacity-class grouping. Distances
/// use traversal time; unreachable links are capped so cost arithmetic never overflows.
/// </summary>
public sealed class TaskSequencer
{
    public const long Big = 1_000_000_000L;

    private readonly Instance _instance;
    private readonly TaskCatalog _catalog;
    private readonly IShortestPathService _sp;

    public TaskSequencer(Instance instance, TaskCatalog catalog, IShortestPathService sp)
    {
        _instance = instance;
        _catalog = catalog;
        _sp = sp;
    }

    public long Cap(long d) => d == ShortestPathResult.Unreachable ? Big : d;

    /// <summary>Cheapest legal orientation of a street when approached from <paramref name="from"/>.</summary>
    public (OrientedTask task, long cost) BestApproach(int from, int streetId)
    {
        Street s = _instance.Streets[streetId];
        long forward = Cap(_sp.Distance(from, s.A));
        var best = (task: new OrientedTask(streetId, true), cost: forward);
        if (s.TwoWay)
        {
            long backward = Cap(_sp.Distance(from, s.B));
            if (backward < best.cost) best = (new OrientedTask(streetId, false), backward);
        }
        return best;
    }

    /// <summary>Greedy orientation-aware nearest-neighbour chaining starting from a node.</summary>
    public List<OrientedTask> NearestNeighbour(IEnumerable<int> streetIds, int start)
    {
        var remaining = new List<int>(streetIds);
        var seq = new List<OrientedTask>(remaining.Count);
        int cur = start;
        while (remaining.Count > 0)
        {
            int bestIdx = 0;
            long bestCost = long.MaxValue;
            for (int k = 0; k < remaining.Count; k++)
            {
                long c = BestApproach(cur, remaining[k]).cost;
                if (c < bestCost) { bestCost = c; bestIdx = k; }
            }
            int streetId = remaining[bestIdx];
            remaining.RemoveAt(bestIdx);
            var (task, _) = BestApproach(cur, streetId);
            seq.Add(task);
            cur = _catalog.Exit(task);
        }
        return seq;
    }

    /// <summary>
    /// Groups tasks by descending requirement (30 → 20 → 10) so each capacity class is
    /// contiguous, sequencing each class by nearest-neighbour so the contiguous Split routes are
    /// route-efficient. This is what makes scarce-vehicle instances feasible under Split.
    /// </summary>
    public GiantTour GroupByCapacity(IReadOnlyList<OrientedTask> tasks)
    {
        var classes = new[] { 30, 20, 10 };
        var seq = new List<OrientedTask>(tasks.Count);
        int cur = _instance.Depot;
        foreach (int req in classes)
        {
            var ids = tasks.Where(t => _instance.Streets[t.StreetId].Requirement == req)
                           .Select(t => t.StreetId);
            foreach (var task in NearestNeighbour(ids, cur))
            {
                seq.Add(task);
                cur = _catalog.Exit(task);
            }
        }
        return new GiantTour(seq);
    }
}
