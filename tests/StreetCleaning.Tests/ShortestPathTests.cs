using StreetCleaning.Core.Graph;
using StreetCleaning.Core.ShortestPaths;

namespace StreetCleaning.Tests;

public class ShortestPathTests
{
    [Fact]
    public void Dijkstra_Computes_Reachable_Distances()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);
        var sp = DijkstraEngine.SingleSource(graph, 0);

        Assert.Equal(0, sp.Distance[0]);
        // 0->1 directly costs 30; verify it's the shortest.
        Assert.Equal(30, sp.Distance[1]);
        foreach (long d in sp.Distance)
            Assert.NotEqual(ShortestPathResult.Unreachable, d); // strongly connected
    }

    [Fact]
    public void Path_Reconstruction_Is_Valid_Walk()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);
        var sp = DijkstraEngine.SingleSource(graph, 0);

        Assert.True(sp.TryGetNodePath(4, out var path));
        Assert.Equal(0, path[0]);
        Assert.Equal(4, path[^1]);
        long total = 0;
        for (int i = 1; i < path.Count; i++)
        {
            Assert.True(graph.TryGetStreet(path[i - 1], path[i], out _, out int dt));
            total += dt;
        }
        Assert.Equal(sp.Distance[4], total);
    }

    [Fact]
    public void AStar_Matches_Dijkstra_Distance()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);
        var sp = DijkstraEngine.SingleSource(graph, 0);
        double scale = DijkstraEngine.ComputeTimePerUnit(inst);

        for (int target = 0; target < inst.NodeCount; target++)
        {
            long astar = DijkstraEngine.AStar(graph, inst.Junctions, scale, 0, target, out _);
            Assert.Equal(sp.Distance[target], astar);
        }
    }

    [Fact]
    public void Bidirectional_Matches_Dijkstra_Distance()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);
        var reverse = RoadGraph.BuildReverse(inst);
        var sp = DijkstraEngine.SingleSource(graph, 0);

        for (int target = 0; target < inst.NodeCount; target++)
        {
            long bd = DijkstraEngine.BidirectionalDistance(graph, reverse, 0, target);
            Assert.Equal(sp.Distance[target], bd);
        }
    }

    [Fact]
    public void MultiSource_Assigns_Nearest_Owner()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);
        var (dist, owner) = DijkstraEngine.MultiSource(graph, new[] { 0, 4 });

        Assert.Equal(0, dist[0]);
        Assert.Equal(0, dist[4]);
        Assert.Equal(0, owner[0]);
        Assert.Equal(4, owner[4]);
        foreach (long d in dist)
            Assert.NotEqual(ShortestPathResult.Unreachable, d);
    }

    [Fact]
    public void Cache_Reuses_Single_Source_Results()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);
        var cache = new ShortestPathCache(graph);
        cache.SetRelevantNodes(ShortestPathCache.DefaultRelevantNodes(inst), prewarm: true);

        long d = cache.Distance(0, 4);
        Assert.Equal(DijkstraEngine.SingleSource(graph, 0).Distance[4], d);
        Assert.True(cache.CachedSourceCount > 0);
        // Re-querying the same source must not add a new cache entry.
        int before = cache.CachedSourceCount;
        _ = cache.Distance(0, 1);
        Assert.Equal(before, cache.CachedSourceCount);
    }
}
