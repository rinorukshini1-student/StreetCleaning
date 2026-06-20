using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.LocalSearch;

/// <summary>
/// Precomputed nearest-neighbour lists over cleanable streets (Section 14 candidate lists).
/// Used by VND and ALNS on large instances to prune relocation/insertion scans to spatially
/// related routes instead of enumerating the full fleet × position cross-product.
/// </summary>
public sealed class TaskCandidateLists
{
    private readonly int[][] _neighbors;
    private readonly int _streetCount;

    private TaskCandidateLists(int[][] neighbors, int streetCount)
    {
        _neighbors = neighbors;
        _streetCount = streetCount;
    }

    public bool IsEnabled => _neighbors.Length > 0;

    public ReadOnlySpan<int> Neighbors(int streetId) =>
        (uint)streetId < (uint)_streetCount ? _neighbors[streetId] : ReadOnlySpan<int>.Empty;

    public static TaskCandidateLists? Build(Instance instance, TaskCatalog catalog,
        IShortestPathService sp, int k)
    {
        if (k <= 0) return null;
        int n = instance.StreetCount;
        var lists = new int[n][];
        var cleanable = catalog.CleanableStreetIds;

        foreach (int sid in cleanable)
        {
            var dists = new List<(int other, long d)>(cleanable.Length);
            var s = instance.Streets[sid];
            foreach (int other in cleanable)
            {
                if (other == sid) continue;
                var o = instance.Streets[other];
                long d = StreetDistance(sp, s, o);
                dists.Add((other, d));
            }
            dists.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.other.CompareTo(b.other));
            int take = Math.Min(k, dists.Count);
            var arr = new int[take];
            for (int i = 0; i < take; i++) arr[i] = dists[i].other;
            lists[sid] = arr;
        }

        for (int i = 0; i < n; i++)
            lists[i] ??= Array.Empty<int>();

        return new TaskCandidateLists(lists, n);
    }

    private static long StreetDistance(IShortestPathService sp, Street a, Street b)
    {
        long best = long.MaxValue;
        foreach (int ea in new[] { a.A, a.B })
            foreach (int eb in new[] { b.A, b.B })
            {
                long d = sp.Distance(ea, eb);
                if (d == ShortestPathResult.Unreachable) d = 1_000_000_000L;
                best = Math.Min(best, d);
            }
        return best;
    }

    /// <summary>True if <paramref name="route"/> is empty or serves a candidate neighbour of
    /// <paramref name="streetId"/>.</summary>
    public bool RouteIsCandidate(int streetId, RouteState route)
    {
        if (!IsEnabled || route.Tasks.Count == 0) return true;
        ReadOnlySpan<int> neigh = Neighbors(streetId);
        foreach (OrientedTask t in route.Tasks)
            foreach (int n in neigh)
                if (t.StreetId == n) return true;
        return false;
    }
}
