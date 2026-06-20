using StreetCleaning.Core.Graph;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core;

/// <summary>
/// Immutable, shareable per-instance context: the parsed instance, the traversal graph (and
/// its reverse), the lazy shortest-path cache, the task catalog and optional candidate lists.
/// Built once and reused by construction, Split, local search and the validator. Safe to share
/// across islands/threads because every component it holds is read-only or internally thread-safe.
/// </summary>
public sealed class SolverContext
{
    private SolverContext(Instance instance, RoadGraph graph, RoadGraph reverseGraph,
        ShortestPathCache shortestPaths, TaskCatalog catalog, TaskCandidateLists? candidateLists)
    {
        Instance = instance;
        Graph = graph;
        ReverseGraph = reverseGraph;
        ShortestPaths = shortestPaths;
        Catalog = catalog;
        CandidateLists = candidateLists;
    }

    public Instance Instance { get; }

    public RoadGraph Graph { get; }

    public RoadGraph ReverseGraph { get; }

    public ShortestPathCache ShortestPaths { get; }

    public TaskCatalog Catalog { get; }

    public TaskCandidateLists? CandidateLists { get; }

    public static SolverContext Build(Instance instance, bool prewarm = true, int candidateListSize = 0)
    {
        var graph = RoadGraph.Build(instance);
        var reverse = RoadGraph.BuildReverse(instance);
        var cache = new ShortestPathCache(graph);
        cache.SetRelevantNodes(ShortestPathCache.DefaultRelevantNodes(instance), prewarm);
        var catalog = new TaskCatalog(instance);
        TaskCandidateLists? lists = candidateListSize > 0
            ? TaskCandidateLists.Build(instance, catalog, cache, candidateListSize)
            : null;
        return new SolverContext(instance, graph, reverse, cache, catalog, lists);
    }
}