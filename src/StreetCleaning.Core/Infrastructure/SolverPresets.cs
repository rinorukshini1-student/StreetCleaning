namespace StreetCleaning.Core.Infrastructure;

/// <summary>Named configuration presets for the three instance-size regimes (Section 28).</summary>
public static class SolverPresets
{
    public static SolverConfig Small() => new()
    {
        PopulationSize = 24,
        OffspringPerGeneration = 16,
        EducationIntensity = 6.0,
        WorkerCount = 1,
        IslandMigrationRounds = 1,
        ExactMaxRouteTasks = 16,
        AlnsIntensity = 100,
        VndMaxIterations = 50_000,
        CandidateListSize = 0,
        RoutePoolLimit = 20_000,
        StagnationThreshold = 25,
    };

    public static SolverConfig Medium() => new()
    {
        PopulationSize = 30,
        OffspringPerGeneration = 20,
        EducationIntensity = 4.0,
        WorkerCount = Math.Min(Environment.ProcessorCount, 8),
        IslandMigrationRounds = 2,
        ExactMaxRouteTasks = 14,
        AlnsIntensity = 60,
        VndMaxIterations = 30_000,
        CandidateListSize = 0,
        RoutePoolLimit = 50_000,
        StagnationThreshold = 30,
    };

    public static SolverConfig Large() => new()
    {
        PopulationSize = 18,
        OffspringPerGeneration = 10,
        EducationIntensity = 2.0,
        WorkerCount = Math.Min(Environment.ProcessorCount, 16),
        IslandMigrationRounds = 3,
        ExactMaxRouteTasks = 8,
        AlnsIntensity = 35,
        VndMaxIterations = 5_000,
        CandidateListSize = 20,
        RoutePoolLimit = 8_000,
        ElitePoolLimit = 20,
        StagnationThreshold = 20,
        MutationRate = 0.3,
    };

    /// <summary>Merges a preset as defaults, then overlays any non-default user values from
    /// <paramref name="user"/> (seed, time limit, worker override preserved).</summary>
    public static SolverConfig Merge(InstanceSizeClass size, SolverConfig user)
    {
        SolverConfig preset = size switch
        {
            InstanceSizeClass.Small => Small(),
            InstanceSizeClass.Large => Large(),
            _ => Medium(),
        };
        preset.Seed = user.Seed;
        preset.GlobalTimeLimitSeconds = user.GlobalTimeLimitSeconds;
        if (user.WorkerCount != SolverConfig.Default().WorkerCount)
            preset.WorkerCount = user.WorkerCount;
        preset.EnableProfiling = user.EnableProfiling;
        return preset;
    }
}
