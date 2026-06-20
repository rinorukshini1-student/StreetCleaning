namespace StreetCleaning.Core.Construction;

/// <summary>
/// The Giant Tour construction strategies. Each produces a structurally different global
/// ordering of service streets so the initial population is diverse (Section 8).
/// </summary>
public enum ConstructionStrategy
{
    /// <summary>Nearest-neighbour over required edges first, optionals appended by proximity.</summary>
    RuralPostman,

    /// <summary>Greedy nearest task from the current position.</summary>
    NearestTask,

    /// <summary>Nearest task chosen randomly from a restricted candidate list.</summary>
    RandomizedGreedy,

    /// <summary>Regret-2 cheapest insertion.</summary>
    RegretInsertion,

    /// <summary>Farthest-task insertion at cheapest position.</summary>
    FarthestInsertion,

    /// <summary>Savings-style ordering (tasks far from the depot are chained first).</summary>
    SavingsBased,

    /// <summary>Longest streets first (maximize coverage early).</summary>
    CoverageFirst,

    /// <summary>Group by ascending requirement so light streets pair with small vehicles.</summary>
    EfficiencyFirst,

    /// <summary>Heavy mandatory streets first (the hardest constraints).</summary>
    DifficultMandatoryFirst,

    /// <summary>Highest-requirement streets first (fewest capable vehicles).</summary>
    VehicleScarcityFirst,

    /// <summary>Shortest-path clustering, then nearest-neighbour within each cluster.</summary>
    ClusterFirst,
}
