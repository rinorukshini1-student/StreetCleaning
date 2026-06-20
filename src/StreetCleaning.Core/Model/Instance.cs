namespace StreetCleaning.Core.Model;

/// <summary>
/// A fully parsed problem instance: the city graph, the fleet and the scoring
/// constants. Immutable after construction; all derived quantities are computed once.
/// </summary>
public sealed class Instance
{
    public Instance(
        int nodeCount,
        int timeLimit,
        int depot,
        double alpha,
        Junction[] junctions,
        Street[] streets,
        VehicleType[] fleet,
        string? name = null)
    {
        if (nodeCount <= 0) throw new ArgumentException("Node count must be positive.", nameof(nodeCount));
        if (junctions.Length != nodeCount)
            throw new ArgumentException($"Expected {nodeCount} junctions, got {junctions.Length}.");
        if (depot < 0 || depot >= nodeCount)
            throw new ArgumentException($"Depot {depot} out of range [0,{nodeCount}).");
        if (timeLimit <= 0) throw new ArgumentException("Time limit must be positive.", nameof(timeLimit));
        if (alpha < 0 || alpha > 1) throw new ArgumentException("Alpha must be in [0,1].", nameof(alpha));
        if (fleet.Length == 0) throw new ArgumentException("Fleet must contain at least one vehicle.");

        Name = name ?? "instance";
        NodeCount = nodeCount;
        TimeLimit = timeLimit;
        Depot = depot;
        Alpha = alpha;
        Junctions = junctions;
        Streets = streets;
        Fleet = fleet;

        var mandatory = new List<int>();
        var optional = new List<int>();
        double lMax = 0;
        double wMax = 0;
        foreach (var s in streets)
        {
            if (s.Category == StreetCategory.Mandatory) mandatory.Add(s.Id);
            else if (s.Category == StreetCategory.Optional) optional.Add(s.Id);

            if (s.IsCleanable)
            {
                lMax += s.Length;
                wMax += (VehicleType.Large.Capacity() - s.Requirement) * s.LengthKm;
            }
        }

        MandatoryStreetIds = mandatory.ToArray();
        OptionalStreetIds = optional.ToArray();
        LMax = lMax;
        WMax = wMax;

        int small = 0, medium = 0, large = 0;
        foreach (var v in fleet)
        {
            switch (v)
            {
                case VehicleType.Small: small++; break;
                case VehicleType.Medium: medium++; break;
                case VehicleType.Large: large++; break;
            }
        }
        SmallCount = small;
        MediumCount = medium;
        LargeCount = large;
    }

    public string Name { get; }

    public int NodeCount { get; }

    public int StreetCount => Streets.Length;

    /// <summary>Time limit T (seconds) shared by every vehicle.</summary>
    public int TimeLimit { get; }

    /// <summary>Number of vehicles C.</summary>
    public int VehicleCount => Fleet.Length;

    /// <summary>Depot junction index S.</summary>
    public int Depot { get; }

    /// <summary>Coverage/efficiency trade-off weight.</summary>
    public double Alpha { get; }

    public Junction[] Junctions { get; }

    public Street[] Streets { get; }

    public VehicleType[] Fleet { get; }

    public int[] MandatoryStreetIds { get; }

    public int[] OptionalStreetIds { get; }

    public int SmallCount { get; }

    public int MediumCount { get; }

    public int LargeCount { get; }

    /// <summary>Sum of lengths of all mandatory and optional streets (coverage normalizer).</summary>
    public double LMax { get; }

    /// <summary>Worst-case water waste if every cleanable street were cleaned by a Large vehicle.</summary>
    public double WMax { get; }

    public Street StreetById(int id) => Streets[id];

    /// <summary>Number of vehicles of the given type in the fleet.</summary>
    public int CountOf(VehicleType type) => type switch
    {
        VehicleType.Small => SmallCount,
        VehicleType.Medium => MediumCount,
        VehicleType.Large => LargeCount,
        _ => 0,
    };
}
