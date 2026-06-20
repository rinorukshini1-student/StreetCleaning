using System.Text.Json;
using System.Text.Json.Serialization;

namespace StreetCleaning.Core.Infrastructure;

/// <summary>
/// All tunable solver parameters (Section 24 of the specification). Loaded from a JSON
/// configuration file so that no dataset-specific behavior is hard-coded. Every field has
/// a sensible default; later phases consume these values.
/// </summary>
public sealed class SolverConfig
{
    // Evolution.
    public int PopulationSize { get; set; } = 30;
    public int EliteCount { get; set; } = 8;
    public int OffspringPerGeneration { get; set; } = 20;
    public double MutationRate { get; set; } = 0.2;

    /// <summary>Neighbours used when scoring an individual's diversity contribution.</summary>
    public int DiversityNeighbors { get; set; } = 5;

    /// <summary>Fraction of the population treated as "elite" in biased-fitness ranking.</summary>
    public double SurvivorEliteFraction { get; set; } = 0.4;

    /// <summary>Education (local search) move budget multiplier, relative to task count.</summary>
    public double EducationIntensity { get; set; } = 4.0;
    public Dictionary<string, double> CrossoverWeights { get; set; } = new()
    {
        ["OrderedCrossover"] = 1.0,
        ["EdgeAssembly"] = 1.0,
        ["RouteBased"] = 1.0,
        ["SegmentPreserving"] = 1.0,
        ["OxGiantTour"] = 1.0,
        ["BestCostRoute"] = 1.0,
    };

    // Local search / intensification.
    public int VndIntensity { get; set; } = 3;

    /// <summary>Hard cap on VND outer iterations (scales down automatically on large instances).</summary>
    public int VndMaxIterations { get; set; } = 30_000;

    /// <summary>Nearest-neighbour list size for candidate-list pruning (0 = disabled / auto).</summary>
    public int CandidateListSize { get; set; } = 0;

    /// <summary>Collect per-phase timings and memory stats at the end of a solve.</summary>
    public bool EnableProfiling { get; set; } = false;

    /// <summary>Run an ALNS intensification on the best every N generations (0 disables; the
    /// dedicated end-of-run ALNS polish always runs).</summary>
    public int AlnsFrequency { get; set; } = 0;

    /// <summary>Ruin-and-recreate iterations per ALNS invocation.</summary>
    public int AlnsIntensity { get; set; } = 60;

    /// <summary>Minimum / maximum fraction of cleanable streets removed by a destroy operator.</summary>
    public double AlnsDestroyMinFraction { get; set; } = 0.10;
    public double AlnsDestroyMaxFraction { get; set; } = 0.35;

    /// <summary>Simulated-annealing acceptance temperatures (in objective units).</summary>
    public double AlnsStartTemperature { get; set; } = 0.02;
    public double AlnsEndTemperature { get; set; } = 0.0002;

    /// <summary>Adaptive operator-weight reaction factor and scoring segment length.</summary>
    public double AlnsWeightReaction { get; set; } = 0.3;
    public int AlnsSegmentLength { get; set; } = 30;

    // Pools.
    public int RoutePoolLimit { get; set; } = 50_000;
    public int ElitePoolLimit { get; set; } = 40;

    // Exact components.
    public int SetPartitioningInterval { get; set; } = 25;
    public int ExactImprovementInterval { get; set; } = 50;
    public double ExactTimeLimitSeconds { get; set; } = 5.0;

    /// <summary>Maximum route size for the exact (Held–Karp) per-route reordering; larger routes
    /// are left to VND because 2^n becomes intractable.</summary>
    public int ExactMaxRouteTasks { get; set; } = 14;

    // Parallelism / islands.
    public int MigrationInterval { get; set; } = 15;
    public int WorkerCount { get; set; } = Environment.ProcessorCount;

    /// <summary>Number of migration rounds in the island model (1 = independent multi-start with a
    /// single cross-island recombination; &gt;1 enables periodic elite migration between rounds).</summary>
    public int IslandMigrationRounds { get; set; } = 2;

    // Stopping / determinism.
    public int StagnationThreshold { get; set; } = 30;
    public double GlobalTimeLimitSeconds { get; set; } = 60.0;
    public int Seed { get; set; } = 12345;

    // Penalties (adaptive starting points; Section 22).
    public double MandatoryPenalty { get; set; } = 1_000_000.0;
    public double TimeViolationPenalty { get; set; } = 1_000.0;
    public double CapacityPenalty { get; set; } = 1_000.0;

    // Instance-size thresholds for automatic strategy selection (Section 28).
    public int SmallInstanceMaxStreets { get; set; } = 60;
    public int LargeInstanceMinStreets { get; set; } = 5_000;
    public int ClusteringThresholdStreets { get; set; } = 8_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static SolverConfig Default() => new();

    /// <summary>Deep copy with an overridden seed (used to give each island a distinct stream).</summary>
    public SolverConfig CloneWithSeed(int seed)
    {
        var clone = JsonSerializer.Deserialize<SolverConfig>(ToJson(), JsonOptions) ?? Default();
        clone.Seed = seed;
        return clone;
    }

    public static SolverConfig Load(string path)
    {
        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<SolverConfig>(json, JsonOptions) ?? Default();
    }

    public void Save(string path) => File.WriteAllText(path, ToJson());

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Classifies an instance by street count for adaptive strategy selection.</summary>
    public InstanceSizeClass Classify(int streetCount)
    {
        if (streetCount <= SmallInstanceMaxStreets) return InstanceSizeClass.Small;
        if (streetCount >= LargeInstanceMinStreets) return InstanceSizeClass.Large;
        return InstanceSizeClass.Medium;
    }
}

public enum InstanceSizeClass
{
    Small,
    Medium,
    Large,
}
