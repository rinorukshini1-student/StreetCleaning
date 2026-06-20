using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.Graph;

/// <summary>
/// The traversal graph built from an <see cref="Instance"/>. Streets are decomposed
/// into directed arcs stored as compressed adjacency lists (CSR-style) for cache-
/// friendly iteration. A direction-aware (from,to) → street lookup supports validation.
/// </summary>
public sealed class RoadGraph
{
    private readonly int[] _offsets;   // CSR row offsets, length N+1
    private readonly Arc[] _arcs;      // CSR arcs, grouped by source node
    private readonly Dictionary<long, int> _pairToStreet; // (from,to) -> streetId

    private RoadGraph(int nodeCount, int[] offsets, Arc[] arcs, Dictionary<long, int> pairToStreet)
    {
        NodeCount = nodeCount;
        _offsets = offsets;
        _arcs = arcs;
        _pairToStreet = pairToStreet;
    }

    public int NodeCount { get; }

    public int ArcCount => _arcs.Length;

    public static RoadGraph Build(Instance instance) => Build(instance, reversed: false);

    /// <summary>Builds the reverse graph (every arc direction flipped) for bidirectional search.</summary>
    public static RoadGraph BuildReverse(Instance instance) => Build(instance, reversed: true);

    private static RoadGraph Build(Instance instance, bool reversed)
    {
        int n = instance.NodeCount;
        var degree = new int[n];
        foreach (var s in instance.Streets)
        {
            int src = reversed ? s.B : s.A;
            degree[src]++;
            if (s.TwoWay) degree[reversed ? s.A : s.B]++;
        }

        var offsets = new int[n + 1];
        for (int i = 0; i < n; i++) offsets[i + 1] = offsets[i] + degree[i];

        int totalArcs = offsets[n];
        var arcs = new Arc[totalArcs];
        var cursor = new int[n];
        Array.Copy(offsets, cursor, n);

        // At most one street per ordered pair, but two-way streets register both directions.
        var pairToStreet = new Dictionary<long, int>(totalArcs);

        foreach (var s in instance.Streets)
        {
            // Forward graph stores legal traversal directions. Reverse graph flips them so
            // that a reverse-search neighbor step corresponds to a forward predecessor.
            (int fa, int fb) = reversed ? (s.B, s.A) : (s.A, s.B);
            arcs[cursor[fa]++] = new Arc(fa, fb, s.Id, s.TraversalTime);
            pairToStreet[Key(fa, fb)] = s.Id;
            if (s.TwoWay)
            {
                arcs[cursor[fb]++] = new Arc(fb, fa, s.Id, s.TraversalTime);
                pairToStreet[Key(fb, fa)] = s.Id;
            }
        }

        return new RoadGraph(n, offsets, arcs, pairToStreet);
    }

    /// <summary>Outgoing arcs from <paramref name="node"/> as a contiguous span.</summary>
    public ReadOnlySpan<Arc> Neighbors(int node) =>
        _arcs.AsSpan(_offsets[node], _offsets[node + 1] - _offsets[node]);

    public int OutDegree(int node) => _offsets[node + 1] - _offsets[node];

    /// <summary>
    /// Returns the street id and traversal time for a legal move from
    /// <paramref name="from"/> to <paramref name="to"/>, or false if no such arc exists
    /// (non-existing connection or one-way direction violation).
    /// </summary>
    public bool TryGetStreet(int from, int to, out int streetId, out int time)
    {
        if (_pairToStreet.TryGetValue(Key(from, to), out streetId))
        {
            foreach (var arc in Neighbors(from))
            {
                if (arc.To == to)
                {
                    time = arc.Time;
                    return true;
                }
            }
        }

        streetId = -1;
        time = 0;
        return false;
    }

    private static long Key(int from, int to) => ((long)from << 32) | (uint)to;
}
