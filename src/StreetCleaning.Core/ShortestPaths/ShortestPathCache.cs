using System.Collections.Concurrent;
using StreetCleaning.Core.Graph;
using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.ShortestPaths;

/// <summary>
/// Lazy, thread-safe shortest-path cache. Single-source Dijkstra results are computed on
/// first use per source node and reused thereafter. Designed to cache only "relevant"
/// nodes so memory stays bounded on large instances (caching every node would be O(N²)).
/// </summary>
public sealed class ShortestPathCache : IShortestPathService
{
    private readonly RoadGraph _graph;
    private readonly ConcurrentDictionary<int, Lazy<ShortestPathResult>> _cache = new();

    public ShortestPathCache(RoadGraph graph)
    {
        _graph = graph;
    }

    /// <summary>
    /// The set of nodes considered worth caching. When non-empty, <see cref="From"/> still
    /// works for any node but only relevant sources are pre-warmed.
    /// </summary>
    public IReadOnlyCollection<int> RelevantNodes { get; private set; } = Array.Empty<int>();

    /// <summary>
    /// Marks the relevant source nodes (depot + cleanable street endpoints by default) and,
    /// if requested, eagerly computes their single-source trees in parallel.
    /// </summary>
    public void SetRelevantNodes(IEnumerable<int> nodes, bool prewarm = false)
    {
        var set = new HashSet<int>(nodes);
        RelevantNodes = set;
        if (prewarm)
            Parallel.ForEach(set, node => _ = From(node));
    }

    /// <summary>Computes the default relevant-node set for an instance.</summary>
    public static IEnumerable<int> DefaultRelevantNodes(Instance instance)
    {
        var set = new HashSet<int> { instance.Depot };
        foreach (var s in instance.Streets)
        {
            if (s.IsCleanable)
            {
                set.Add(s.A);
                set.Add(s.B);
            }
        }
        return set;
    }

    public ShortestPathResult From(int source) =>
        _cache.GetOrAdd(source, s => new Lazy<ShortestPathResult>(
            () => DijkstraEngine.SingleSource(_graph, s),
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;

    public long Distance(int from, int to) => From(from).Distance[to];

    public bool TryGetNodePath(int from, int to, out List<int> path) =>
        From(from).TryGetNodePath(to, out path);

    public bool TryGetStreetPath(int from, int to, out List<int> streets) =>
        From(from).TryGetStreetPath(to, out streets);

    public int CachedSourceCount => _cache.Count;
}
