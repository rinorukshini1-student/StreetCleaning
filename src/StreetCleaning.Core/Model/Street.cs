namespace StreetCleaning.Core.Model;

/// <summary>
/// An immutable description of a single street (graph edge). A two-way street is
/// represented by one <see cref="Street"/> object but produces two traversal arcs
/// in the graph, both preserving this same <see cref="Id"/>.
/// </summary>
public sealed class Street
{
    public Street(int id, int a, int b, bool twoWay, int traversalTime, int length,
        StreetCategory category, int requirement)
    {
        if (a == b)
            throw new ArgumentException($"Street {id} connects a junction to itself ({a}).");
        if (traversalTime <= 0)
            throw new ArgumentException($"Street {id} has non-positive traversal time {traversalTime}.");
        if (length < 0)
            throw new ArgumentException($"Street {id} has negative length {length}.");

        Id = id;
        A = a;
        B = b;
        TwoWay = twoWay;
        TraversalTime = traversalTime;
        Length = length;
        Category = category;
        Requirement = category.IsCleanable() ? requirement : 0;
    }

    /// <summary>Street index, 0..M-1, matching the input line order.</summary>
    public int Id { get; }

    /// <summary>First endpoint junction.</summary>
    public int A { get; }

    /// <summary>Second endpoint junction.</summary>
    public int B { get; }

    /// <summary>True if traversable both directions; false if only A → B.</summary>
    public bool TwoWay { get; }

    /// <summary>Traversal time in seconds (independent of vehicle).</summary>
    public int TraversalTime { get; }

    /// <summary>Physical length in meters. Connector streets have length 0.</summary>
    public int Length { get; }

    public StreetCategory Category { get; }

    /// <summary>Minimum water requirement (liters/km): 10, 20 or 30; 0 for connectors.</summary>
    public int Requirement { get; }

    /// <summary>Length expressed in kilometers (used for water computations).</summary>
    public double LengthKm => Length / 1000.0;

    public bool IsCleanable => Category.IsCleanable();

    /// <summary>True if the street can be traversed from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public bool AllowsTraversal(int from, int to)
    {
        if (from == A && to == B) return true;
        if (TwoWay && from == B && to == A) return true;
        return false;
    }

    /// <summary>Water wasted (liters) if a vehicle of the given capacity cleans this street.</summary>
    public double WaterWaste(int vehicleCapacity) => (vehicleCapacity - Requirement) * LengthKm;

    public override string ToString() =>
        $"Street#{Id}({A}{(TwoWay ? "<->" : "->")}{B}, {Category}, t={TraversalTime}s, len={Length}m, req={Requirement})";
}
