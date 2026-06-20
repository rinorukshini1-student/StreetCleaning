using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.Infrastructure;

/// <summary>
/// Tunes a <see cref="SolverConfig"/> to the instance size class (Section 28). The user's
/// explicit overrides (seed, time limit, worker count from the CLI) are preserved; only
/// search-intensity knobs are scaled so small instances get deeper exact work, medium instances
/// run the full hybrid pipeline, and large instances favour parallelism with pruned intensities.
/// </summary>
public static class AdaptiveConfig
{
    public static SolverConfig Tune(Instance instance, SolverConfig user)
    {
        InstanceSizeClass size = user.Classify(instance.StreetCount);
        SolverConfig cfg = SolverPresets.Merge(size, user);

        switch (size)
        {
            case InstanceSizeClass.Small:
                TuneSmall(cfg, instance);
                break;
            case InstanceSizeClass.Medium:
                TuneMedium(cfg, instance);
                break;
            case InstanceSizeClass.Large:
                TuneLarge(cfg, instance);
                break;
        }

        return cfg;
    }

    /// <summary>Candidate-list size to build for this instance (0 means none).</summary>
    public static int CandidateListSize(Instance instance, SolverConfig cfg)
    {
        if (cfg.CandidateListSize > 0) return cfg.CandidateListSize;
        return cfg.Classify(instance.StreetCount) switch
        {
            InstanceSizeClass.Large => 20,
            InstanceSizeClass.Medium when instance.StreetCount > 200 => 12,
            _ => 0,
        };
    }

    /// <summary>Whether shortest-path trees should be pre-warmed at context build time.</summary>
    public static bool ShouldPrewarmShortestPaths(InstanceSizeClass size) => size != InstanceSizeClass.Large;

    /// <summary>Whether geographic clustering should influence construction on this instance.</summary>
    public static bool UseClustering(Instance instance, SolverConfig cfg) =>
        instance.StreetCount >= cfg.ClusteringThresholdStreets;

    private static void TuneSmall(SolverConfig cfg, Instance instance)
    {
        cfg.WorkerCount = Math.Min(cfg.WorkerCount, 1);
        cfg.PopulationSize = Math.Min(cfg.PopulationSize, 24);
        cfg.OffspringPerGeneration = Math.Min(cfg.OffspringPerGeneration, 16);
        cfg.EducationIntensity = Math.Max(cfg.EducationIntensity, 5.0);
        cfg.ExactMaxRouteTasks = Math.Max(cfg.ExactMaxRouteTasks, 16);
        cfg.AlnsIntensity = Math.Max(cfg.AlnsIntensity, 80);
        cfg.IslandMigrationRounds = 1;
        cfg.RoutePoolLimit = Math.Min(cfg.RoutePoolLimit, 20_000);
        cfg.StagnationThreshold = Math.Max(20, cfg.StagnationThreshold);
        _ = instance;
    }

    private static void TuneMedium(SolverConfig cfg, Instance instance)
    {
        cfg.WorkerCount = Math.Clamp(cfg.WorkerCount, 1, Math.Max(4, Environment.ProcessorCount));
        cfg.IslandMigrationRounds = Math.Max(1, cfg.IslandMigrationRounds);
        _ = instance;
    }

    private static void TuneLarge(SolverConfig cfg, Instance instance)
    {
        cfg.WorkerCount = Math.Max(cfg.WorkerCount, Math.Min(Environment.ProcessorCount, 16));
        cfg.PopulationSize = Math.Min(cfg.PopulationSize, 20);
        cfg.OffspringPerGeneration = Math.Min(cfg.OffspringPerGeneration, 12);
        cfg.EducationIntensity = Math.Min(cfg.EducationIntensity, 2.5);
        cfg.AlnsIntensity = Math.Min(cfg.AlnsIntensity, 40);
        cfg.ExactMaxRouteTasks = Math.Min(cfg.ExactMaxRouteTasks, 10);
        cfg.RoutePoolLimit = Math.Min(cfg.RoutePoolLimit, 10_000);
        cfg.ElitePoolLimit = Math.Min(cfg.ElitePoolLimit, 24);
        cfg.IslandMigrationRounds = Math.Max(2, cfg.IslandMigrationRounds);
        cfg.MutationRate = Math.Max(cfg.MutationRate, 0.25);
        _ = instance;
    }
}
