using StreetCleaning.Core.Graph;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;

namespace StreetCleaning.Core.Construction;

/// <summary>
/// Lightweight geographic clustering for large instances (Section 20). Streets are grouped
/// by graph distance from the depot using a farthest-first seeding scheme on mandatory
/// endpoints, producing balanced clusters that guide cluster-first construction and
/// cross-cluster boundary awareness without rigid partition locking.
/// </summary>
public sealed class StreetClusterer
{
    private readonly Instance _instance;
    private readonly IShortestPathService _sp;

    public StreetClusterer(Instance instance, IShortestPathService sp)
    {
        _instance = instance;
        _sp = sp;
    }

    /// <summary>Partitions <paramref name="streetIds"/> into at most <paramref name="k"/> clusters.</summary>
    public List<List<int>> Cluster(IReadOnlyList<int> streetIds, int k)
    {
        if (streetIds.Count == 0) return [];
        k = Math.Clamp(k, 1, streetIds.Count);

        var centroids = new List<int> { streetIds[0] };
        while (centroids.Count < k)
        {
            int best = streetIds[0];
            long bestDist = -1;
            foreach (int sid in streetIds)
            {
                long minToSeed = long.MaxValue;
                var s = _instance.Streets[sid];
                foreach (int c in centroids)
                {
                    var cs = _instance.Streets[c];
                    long d = Math.Min(
                        _sp.Distance(cs.A, s.A) + _sp.Distance(s.B, cs.B),
                        _sp.Distance(cs.B, s.A) + _sp.Distance(s.B, cs.A));
                    if (d == ShortestPathResult.Unreachable) d = 1_000_000_000L;
                    minToSeed = Math.Min(minToSeed, d);
                }
                if (minToSeed > bestDist) { bestDist = minToSeed; best = sid; }
            }
            centroids.Add(best);
        }

        var clusters = new List<List<int>>(k);
        for (int i = 0; i < k; i++) clusters.Add(new List<int>());

        foreach (int sid in streetIds)
        {
            int best = 0;
            long bestDist = long.MaxValue;
            var s = _instance.Streets[sid];
            for (int c = 0; c < centroids.Count; c++)
            {
                var cs = _instance.Streets[centroids[c]];
                long d = Math.Min(
                    _sp.Distance(cs.A, s.A) + _sp.Distance(s.B, cs.B),
                    _sp.Distance(cs.B, s.A) + _sp.Distance(s.B, cs.A));
                if (d == ShortestPathResult.Unreachable) d = 1_000_000_000L;
                if (d < bestDist) { bestDist = d; best = c; }
            }
            clusters[best].Add(sid);
        }

        clusters.RemoveAll(c => c.Count == 0);
        return clusters;
    }

    /// <summary>Suggested cluster count from fleet size and instance scale.</summary>
    public static int SuggestClusterCount(Instance instance) =>
        Math.Clamp(instance.VehicleCount * 2, 2, Math.Max(2, instance.MandatoryStreetIds.Length / 8));
}
