namespace StreetCleaning.Core.Model;

/// <summary>
/// The concrete route of a single vehicle: the ordered junction path (starting and
/// ending at the depot) and the set of street ids this vehicle cleans along the way.
/// This is the externally-observable form of a route used for output and validation.
/// </summary>
public sealed class VehicleRoute
{
    public VehicleRoute(int vehicleIndex, VehicleType type, List<int> nodePath, List<int> cleanedStreetIds)
    {
        VehicleIndex = vehicleIndex;
        Type = type;
        NodePath = nodePath;
        CleanedStreetIds = cleanedStreetIds;
    }

    /// <summary>Index of this vehicle in the fleet (0..C-1).</summary>
    public int VehicleIndex { get; }

    public VehicleType Type { get; }

    /// <summary>Ordered junctions, including the depot at both ends.</summary>
    public List<int> NodePath { get; }

    /// <summary>Street ids cleaned by this vehicle.</summary>
    public List<int> CleanedStreetIds { get; }

    /// <summary>
    /// Creates an idle depot-only route (vehicle stays parked). The path is the single
    /// depot node, which trivially starts and ends at the depot with zero traversal time.
    /// </summary>
    public static VehicleRoute Empty(int vehicleIndex, VehicleType type, int depot) =>
        new(vehicleIndex, type, new List<int> { depot }, new List<int>());

    public bool IsIdle => CleanedStreetIds.Count == 0;
}
