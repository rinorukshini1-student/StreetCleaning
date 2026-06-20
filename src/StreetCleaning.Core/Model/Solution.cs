namespace StreetCleaning.Core.Model;

/// <summary>
/// A complete candidate solution: one <see cref="VehicleRoute"/> per fleet vehicle.
/// This is the final, externally-observable representation. The internal Giant-Tour
/// representation used by the memetic search (Phase 2+) is converted to this form
/// for scoring, validation and output.
/// </summary>
public sealed class Solution
{
    public Solution(Instance instance, VehicleRoute[] routes)
    {
        Instance = instance;
        Routes = routes;
    }

    public Instance Instance { get; }

    public VehicleRoute[] Routes { get; }

    /// <summary>Creates a trivial solution where every vehicle stays at the depot.</summary>
    public static Solution Idle(Instance instance)
    {
        var routes = new VehicleRoute[instance.VehicleCount];
        for (int i = 0; i < routes.Length; i++)
            routes[i] = VehicleRoute.Empty(i, instance.Fleet[i], instance.Depot);
        return new Solution(instance, routes);
    }
}
