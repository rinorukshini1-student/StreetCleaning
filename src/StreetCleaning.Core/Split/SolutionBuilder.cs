using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Split;

/// <summary>
/// Materializes a <see cref="SplitResult"/> into a concrete <see cref="Solution"/>: it assigns
/// each split route to a free fleet vehicle of the matching type and reconstructs the full
/// junction path by stitching depot→task deadheads, the task street traversals, and the final
/// return to the depot. Unused vehicles receive idle depot-only routes.
/// </summary>
public static class SolutionBuilder
{
    public static Solution FromSplit(Instance instance, IShortestPathService sp, TaskCatalog catalog, SplitResult split)
    {
        int depot = instance.Depot;
        var routes = new VehicleRoute[instance.VehicleCount];

        // Free vehicle indices grouped by type, assigned in fleet order for determinism.
        var free = new Dictionary<VehicleType, Queue<int>>
        {
            [VehicleType.Small] = new Queue<int>(),
            [VehicleType.Medium] = new Queue<int>(),
            [VehicleType.Large] = new Queue<int>(),
        };
        for (int v = 0; v < instance.Fleet.Length; v++)
            free[instance.Fleet[v]].Enqueue(v);

        foreach (SplitRoute route in split.Routes)
        {
            if (free[route.Type].Count == 0)
                throw new InvalidOperationException($"Split used more {route.Type} vehicles than available.");

            int vehicle = free[route.Type].Dequeue();
            var path = new List<int> { depot };
            var cleaned = new List<int>(route.Tasks.Count);
            int cur = depot;

            foreach (OrientedTask task in route.Tasks)
            {
                int entry = catalog.Entry(task);
                int exit = catalog.Exit(task);

                AppendDeadhead(sp, path, cur, entry);
                path.Add(exit); // traverse (and clean) the task street in its orientation
                cleaned.Add(task.StreetId);
                cur = exit;
            }

            AppendDeadhead(sp, path, cur, depot);
            routes[vehicle] = new VehicleRoute(vehicle, route.Type, path, cleaned);
        }

        for (int v = 0; v < routes.Length; v++)
            routes[v] ??= VehicleRoute.Empty(v, instance.Fleet[v], depot);

        return new Solution(instance, routes);
    }

    private static void AppendDeadhead(IShortestPathService sp, List<int> path, int from, int to)
    {
        if (from == to) return;
        if (!sp.TryGetNodePath(from, to, out var dh) || dh.Count == 0)
            throw new InvalidOperationException($"No path from {from} to {to} while building route.");
        for (int k = 1; k < dh.Count; k++) // skip the first node (already the path tail)
            path.Add(dh[k]);
    }
}
