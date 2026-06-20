namespace StreetCleaning.Core.ShortestPaths;

/// <summary>
/// Provides traversal-time distances and path reconstruction between junctions.
/// Implementations may cache results for "relevant" source nodes (depot, endpoints of
/// mandatory/optional streets, cluster boundaries) to amortize repeated queries.
/// </summary>
public interface IShortestPathService
{
    /// <summary>Shortest traversal time from <paramref name="from"/> to <paramref name="to"/>.</summary>
    long Distance(int from, int to);

    /// <summary>Reconstructs the node path (inclusive endpoints); false if unreachable.</summary>
    bool TryGetNodePath(int from, int to, out List<int> path);

    /// <summary>Reconstructs the ordered street ids from <paramref name="from"/> to <paramref name="to"/>.</summary>
    bool TryGetStreetPath(int from, int to, out List<int> streets);

    /// <summary>Cached single-source result from <paramref name="source"/>.</summary>
    ShortestPathResult From(int source);
}
