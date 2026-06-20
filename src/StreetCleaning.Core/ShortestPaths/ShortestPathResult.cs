namespace StreetCleaning.Core.ShortestPaths;

/// <summary>
/// Result of a single-source shortest-path computation: distances (traversal time)
/// and predecessor information sufficient to reconstruct paths.
/// </summary>
public sealed class ShortestPathResult
{
    public const long Unreachable = long.MaxValue;

    public ShortestPathResult(int source, long[] distance, int[] predNode, int[] predStreet)
    {
        Source = source;
        Distance = distance;
        PredNode = predNode;
        PredStreet = predStreet;
    }

    public int Source { get; }

    /// <summary>Distance[v] = minimum traversal time from source to v, or <see cref="Unreachable"/>.</summary>
    public long[] Distance { get; }

    /// <summary>Predecessor node of v on a shortest path, or -1.</summary>
    public int[] PredNode { get; }

    /// <summary>Street id used to reach v from its predecessor, or -1.</summary>
    public int[] PredStreet { get; }

    public bool IsReachable(int target) => Distance[target] != Unreachable;

    /// <summary>
    /// Reconstructs the node sequence from source to <paramref name="target"/> (inclusive
    /// of both endpoints). Returns false if the target is unreachable.
    /// </summary>
    public bool TryGetNodePath(int target, out List<int> path)
    {
        path = new List<int>();
        if (Distance[target] == Unreachable) return false;

        for (int cur = target; cur != -1; cur = PredNode[cur])
        {
            path.Add(cur);
            if (cur == Source) break;
        }
        path.Reverse();
        return path.Count > 0 && path[0] == Source;
    }

    /// <summary>Reconstructs the ordered street ids traversed from source to target.</summary>
    public bool TryGetStreetPath(int target, out List<int> streets)
    {
        streets = new List<int>();
        if (Distance[target] == Unreachable) return false;

        for (int cur = target; cur != Source && cur != -1; cur = PredNode[cur])
            streets.Add(PredStreet[cur]);
        streets.Reverse();
        return true;
    }
}
