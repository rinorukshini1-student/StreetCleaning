using StreetCleaning.Core.Graph;
using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.ShortestPaths;

/// <summary>
/// Label-setting shortest-path algorithms over a <see cref="RoadGraph"/>, using
/// traversal time as the arc cost. Floyd–Warshall is intentionally avoided; all
/// routines are Dijkstra-family (single-source, multi-source, bidirectional, A*).
/// </summary>
public static class DijkstraEngine
{
    /// <summary>Classic single-source Dijkstra with predecessor tracking.</summary>
    public static ShortestPathResult SingleSource(RoadGraph graph, int source)
    {
        int n = graph.NodeCount;
        var dist = new long[n];
        var predNode = new int[n];
        var predStreet = new int[n];
        Array.Fill(dist, ShortestPathResult.Unreachable);
        Array.Fill(predNode, -1);
        Array.Fill(predStreet, -1);

        var heap = new PriorityQueue<int, long>();
        dist[source] = 0;
        heap.Enqueue(source, 0);

        while (heap.TryDequeue(out int u, out long d))
        {
            if (d > dist[u]) continue; // stale entry
            foreach (var arc in graph.Neighbors(u))
            {
                long nd = d + arc.Time;
                if (nd < dist[arc.To])
                {
                    dist[arc.To] = nd;
                    predNode[arc.To] = u;
                    predStreet[arc.To] = arc.StreetId;
                    heap.Enqueue(arc.To, nd);
                }
            }
        }

        return new ShortestPathResult(source, dist, predNode, predStreet);
    }

    /// <summary>
    /// Multi-source Dijkstra: distance of each node to its nearest source, plus the
    /// owning source. Useful for cluster boundary computations and sweep seeding.
    /// </summary>
    public static (long[] Distance, int[] Owner) MultiSource(RoadGraph graph, IEnumerable<int> sources)
    {
        int n = graph.NodeCount;
        var dist = new long[n];
        var owner = new int[n];
        Array.Fill(dist, ShortestPathResult.Unreachable);
        Array.Fill(owner, -1);

        var heap = new PriorityQueue<int, long>();
        foreach (int s in sources)
        {
            if (dist[s] != 0)
            {
                dist[s] = 0;
                owner[s] = s;
                heap.Enqueue(s, 0);
            }
        }

        while (heap.TryDequeue(out int u, out long d))
        {
            if (d > dist[u]) continue;
            foreach (var arc in graph.Neighbors(u))
            {
                long nd = d + arc.Time;
                if (nd < dist[arc.To])
                {
                    dist[arc.To] = nd;
                    owner[arc.To] = owner[u];
                    heap.Enqueue(arc.To, nd);
                }
            }
        }

        return (dist, owner);
    }

    /// <summary>
    /// Point-to-point distance via bidirectional Dijkstra. Returns the shortest
    /// traversal time, or <see cref="ShortestPathResult.Unreachable"/> if disconnected.
    /// The reverse search uses the implicit reverse graph derived from forward arcs.
    /// </summary>
    public static long BidirectionalDistance(RoadGraph graph, RoadGraph reverse, int source, int target)
    {
        if (source == target) return 0;
        int n = graph.NodeCount;

        var distF = new long[n];
        var distB = new long[n];
        Array.Fill(distF, ShortestPathResult.Unreachable);
        Array.Fill(distB, ShortestPathResult.Unreachable);

        var heapF = new PriorityQueue<int, long>();
        var heapB = new PriorityQueue<int, long>();
        distF[source] = 0; heapF.Enqueue(source, 0);
        distB[target] = 0; heapB.Enqueue(target, 0);

        long best = ShortestPathResult.Unreachable;

        while (heapF.Count > 0 || heapB.Count > 0)
        {
            // Stop when the sum of the two frontiers can no longer improve the best meeting.
            long topF = heapF.Count > 0 ? PeekPriority(heapF) : ShortestPathResult.Unreachable;
            long topB = heapB.Count > 0 ? PeekPriority(heapB) : ShortestPathResult.Unreachable;
            if (best != ShortestPathResult.Unreachable &&
                SafeAdd(topF, topB) >= best)
                break;

            if (topF <= topB && heapF.Count > 0)
                StepBidir(graph, heapF, distF, distB, ref best);
            else if (heapB.Count > 0)
                StepBidir(reverse, heapB, distB, distF, ref best);
            else if (heapF.Count > 0)
                StepBidir(graph, heapF, distF, distB, ref best);
            else
                break;
        }

        return best;
    }

    private static void StepBidir(RoadGraph g, PriorityQueue<int, long> heap,
        long[] distThis, long[] distOther, ref long best)
    {
        if (!heap.TryDequeue(out int u, out long d)) return;
        if (d > distThis[u]) return;
        foreach (var arc in g.Neighbors(u))
        {
            long nd = d + arc.Time;
            if (nd < distThis[arc.To])
            {
                distThis[arc.To] = nd;
                heap.Enqueue(arc.To, nd);
                if (distOther[arc.To] != ShortestPathResult.Unreachable)
                {
                    long meet = SafeAdd(nd, distOther[arc.To]);
                    if (meet < best) best = meet;
                }
            }
        }
    }

    /// <summary>
    /// A* point-to-point search using an admissible Euclidean-time heuristic. Returns
    /// the shortest traversal time and (optionally) the node path. Falls back to a zero
    /// heuristic (plain Dijkstra) when no coordinate scale is supplied.
    /// </summary>
    public static long AStar(RoadGraph graph, Junction[] coords, double timePerUnit,
        int source, int target, out List<int> path)
    {
        int n = graph.NodeCount;
        var dist = new long[n];
        var pred = new int[n];
        Array.Fill(dist, ShortestPathResult.Unreachable);
        Array.Fill(pred, -1);

        var heap = new PriorityQueue<int, long>();
        dist[source] = 0;
        heap.Enqueue(source, Heuristic(source));

        long Heuristic(int node)
        {
            if (timePerUnit <= 0) return 0;
            double euclid = coords[node].DistanceTo(coords[target]);
            return (long)Math.Floor(euclid * timePerUnit);
        }

        while (heap.TryDequeue(out int u, out long _))
        {
            if (u == target) break;
            long du = dist[u];
            foreach (var arc in graph.Neighbors(u))
            {
                long nd = du + arc.Time;
                if (nd < dist[arc.To])
                {
                    dist[arc.To] = nd;
                    pred[arc.To] = u;
                    heap.Enqueue(arc.To, SafeAdd(nd, Heuristic(arc.To)));
                }
            }
        }

        path = new List<int>();
        if (dist[target] == ShortestPathResult.Unreachable) return ShortestPathResult.Unreachable;
        for (int cur = target; cur != -1; cur = pred[cur])
        {
            path.Add(cur);
            if (cur == source) break;
        }
        path.Reverse();
        return dist[target];
    }

    /// <summary>
    /// The largest admissible A* heuristic scale: the minimum ratio of traversal time to
    /// straight-line distance over all arcs. Multiplying a node's Euclidean distance to the
    /// target by this value never overestimates the true remaining time.
    /// </summary>
    public static double ComputeTimePerUnit(Instance instance)
    {
        double min = double.PositiveInfinity;
        foreach (var s in instance.Streets)
        {
            double euclid = instance.Junctions[s.A].DistanceTo(instance.Junctions[s.B]);
            if (euclid > 1e-12)
            {
                double ratio = s.TraversalTime / euclid;
                if (ratio < min) min = ratio;
            }
        }
        return double.IsPositiveInfinity(min) ? 0 : min;
    }

    private static long PeekPriority(PriorityQueue<int, long> heap)
    {
        heap.TryPeek(out _, out long p);
        return p;
    }

    private static long SafeAdd(long a, long b)
    {
        if (a == ShortestPathResult.Unreachable || b == ShortestPathResult.Unreachable)
            return ShortestPathResult.Unreachable;
        return a + b;
    }
}
