using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.LocalSearch;

/// <summary>
/// Geometry helper for route-level local search: deadhead distances and O(1) time deltas for
/// inserting, removing and replacing tasks. All distances are traversal times; unreachable links
/// are capped to a large finite value so arithmetic never overflows.
/// </summary>
public sealed class RouteGeometry
{
    public const long Big = 1_000_000_000L;

    private readonly IShortestPathService _sp;
    private readonly TaskCatalog _catalog;

    public RouteGeometry(Instance instance, IShortestPathService sp, TaskCatalog catalog)
    {
        Depot = instance.Depot;
        _sp = sp;
        _catalog = catalog;
    }

    public int Depot { get; }

    public TaskCatalog Catalog => _catalog;

    public long Dist(int a, int b)
    {
        long d = _sp.Distance(a, b);
        return d == ShortestPathResult.Unreachable ? Big : d;
    }

    /// <summary>Total time of a route: depot → tasks → depot.</summary>
    public long RouteTime(IReadOnlyList<OrientedTask> tasks)
    {
        if (tasks.Count == 0) return 0;
        long t = Dist(Depot, _catalog.Entry(tasks[0]));
        for (int i = 0; i < tasks.Count; i++)
        {
            t += _catalog.TraversalTime(tasks[i]);
            if (i > 0) t += Dist(_catalog.Exit(tasks[i - 1]), _catalog.Entry(tasks[i]));
        }
        t += Dist(_catalog.Exit(tasks[^1]), Depot);
        return t;
    }

    /// <summary>Change in route time from inserting <paramref name="task"/> before position pos.</summary>
    public long InsertDelta(IReadOnlyList<OrientedTask> tasks, int pos, OrientedTask task)
    {
        int prevExit = pos == 0 ? Depot : _catalog.Exit(tasks[pos - 1]);
        int nextEntry = pos == tasks.Count ? Depot : _catalog.Entry(tasks[pos]);
        long baseLink = Dist(prevExit, nextEntry);
        return _catalog.TraversalTime(task)
               + Dist(prevExit, _catalog.Entry(task))
               + Dist(_catalog.Exit(task), nextEntry)
               - baseLink;
    }

    /// <summary>Change in route time from removing the task at position pos (negative or zero).</summary>
    public long RemoveDelta(IReadOnlyList<OrientedTask> tasks, int pos)
    {
        OrientedTask t = tasks[pos];
        int prevExit = pos == 0 ? Depot : _catalog.Exit(tasks[pos - 1]);
        int nextEntry = pos == tasks.Count - 1 ? Depot : _catalog.Entry(tasks[pos + 1]);
        long baseLink = Dist(prevExit, nextEntry);
        return baseLink
               - _catalog.TraversalTime(t)
               - Dist(prevExit, _catalog.Entry(t))
               - Dist(_catalog.Exit(t), nextEntry);
    }

    /// <summary>Change in route time from replacing the task at pos with <paramref name="repl"/> (same slot).</summary>
    public long ReplaceDelta(IReadOnlyList<OrientedTask> tasks, int pos, OrientedTask repl)
    {
        OrientedTask old = tasks[pos];
        int prevExit = pos == 0 ? Depot : _catalog.Exit(tasks[pos - 1]);
        int nextEntry = pos == tasks.Count - 1 ? Depot : _catalog.Entry(tasks[pos + 1]);
        long add = _catalog.TraversalTime(repl) + Dist(prevExit, _catalog.Entry(repl)) + Dist(_catalog.Exit(repl), nextEntry);
        long rem = _catalog.TraversalTime(old) + Dist(prevExit, _catalog.Entry(old)) + Dist(_catalog.Exit(old), nextEntry);
        return add - rem;
    }

    /// <summary>Change in route time from flipping the orientation of the task at pos (two-way only).</summary>
    public long FlipDelta(IReadOnlyList<OrientedTask> tasks, int pos)
    {
        OrientedTask cur = tasks[pos];
        return ReplaceDelta(tasks, pos, cur.Reversed());
    }
}
