namespace StreetCleaning.Core.Infrastructure;

/// <summary>Specialized search bias assigned to each parallel island (Section 21).</summary>
public enum IslandProfile
{
    Balanced,
    CoverageFirst,
    EfficiencyFirst,
    AggressiveMutation,
    AlnsHeavy,
}

/// <summary>Derives per-island configuration variants so parallel searches explore different
/// objective/emphasis regions instead of duplicating the same parameters.</summary>
public static class IslandProfiles
{
    private static readonly IslandProfile[] Rotation =
    [
        IslandProfile.Balanced,
        IslandProfile.CoverageFirst,
        IslandProfile.EfficiencyFirst,
        IslandProfile.AggressiveMutation,
        IslandProfile.AlnsHeavy,
    ];

    public static IslandProfile ForIsland(int islandIndex) => Rotation[islandIndex % Rotation.Length];

    public static SolverConfig Apply(SolverConfig baseCfg, IslandProfile profile)
    {
        SolverConfig cfg = baseCfg.CloneWithSeed(baseCfg.Seed);
        switch (profile)
        {
            case IslandProfile.CoverageFirst:
                cfg.MutationRate = Math.Min(0.15, cfg.MutationRate);
                cfg.EducationIntensity = Math.Max(cfg.EducationIntensity, 4.0);
                cfg.AlnsDestroyMaxFraction = Math.Max(cfg.AlnsDestroyMaxFraction, 0.30);
                break;
            case IslandProfile.EfficiencyFirst:
                cfg.MutationRate = Math.Min(0.18, cfg.MutationRate);
                cfg.EducationIntensity = Math.Max(cfg.EducationIntensity, 3.5);
                cfg.AlnsDestroyMinFraction = Math.Min(cfg.AlnsDestroyMinFraction, 0.08);
                break;
            case IslandProfile.AggressiveMutation:
                cfg.MutationRate = Math.Max(0.35, cfg.MutationRate);
                cfg.StagnationThreshold = Math.Max(15, cfg.StagnationThreshold / 2);
                cfg.EducationIntensity = Math.Min(cfg.EducationIntensity, 3.0);
                break;
            case IslandProfile.AlnsHeavy:
                cfg.AlnsFrequency = Math.Max(5, cfg.AlnsFrequency);
                cfg.AlnsIntensity = Math.Max(cfg.AlnsIntensity, 80);
                cfg.EducationIntensity = Math.Min(cfg.EducationIntensity, 3.0);
                break;
            case IslandProfile.Balanced:
            default:
                break;
        }
        return cfg;
    }
}
