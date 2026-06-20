using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class PerformanceTests
{
    [Theory]
    [InlineData("example.txt", InstanceSizeClass.Small)]
    [InlineData("train_n.txt", InstanceSizeClass.Medium)]
    [InlineData("train_a.txt", InstanceSizeClass.Medium)]
    [InlineData("train_b.txt", InstanceSizeClass.Medium)]
    public void AdaptiveConfig_Classifies_Instances_By_Street_Count(string file, InstanceSizeClass expected)
    {
        var inst = TestData.LoadDataset(file);
        var cfg = SolverConfig.Default();
        Assert.Equal(expected, cfg.Classify(inst.StreetCount));
    }

    [Fact]
    public void AdaptiveConfig_Small_Instance_Caps_Workers_To_One()
    {
        var inst = TestData.LoadDataset("example.txt");
        var cfg = SolverConfig.Default();
        cfg.WorkerCount = 8;
        var tuned = AdaptiveConfig.Tune(inst, cfg);
        Assert.Equal(1, tuned.WorkerCount);
    }

    [Fact]
    public void IslandProfiles_Produce_Distinct_Variants()
    {
        var baseCfg = SolverConfig.Default();
        baseCfg.Seed = 1;
        var a = IslandProfiles.Apply(baseCfg.CloneWithSeed(1), IslandProfile.CoverageFirst);
        var b = IslandProfiles.Apply(baseCfg.CloneWithSeed(1), IslandProfile.AggressiveMutation);
        Assert.True(b.MutationRate > a.MutationRate);
    }

    [Fact]
    public void StreetClusterer_Partitions_All_Streets()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var clusterer = new StreetClusterer(inst, ctx.ShortestPaths);
        var ids = inst.MandatoryStreetIds.Concat(inst.OptionalStreetIds).ToList();
        var clusters = clusterer.Cluster(ids, 4);
        int total = clusters.Sum(c => c.Count);
        Assert.Equal(ids.Count, total);
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_b.txt")]
    public void HybridSolver_Produces_Valid_Solution(string file)
    {
        var inst = TestData.LoadDataset(file);
        var cfg = SolverConfig.Default();
        cfg.Seed = 9;
        cfg.WorkerCount = 2;
        using var budget = TimeBudget.FromSeconds(60);
        var result = new HybridSolver(inst, cfg).Solve(budget, maxGenerations: 8);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var report = new Validator(inst, ctx.Graph).Validate(result.Solution);
        Assert.True(report.IsValid, report.Format());
    }

    [Fact]
    public void BenchmarkRunner_Aggregates_Multiple_Seeds()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var cfg = SolverConfig.Default();
        cfg.Seed = 1;
        cfg.WorkerCount = 1;
        var report = BenchmarkRunner.Run(inst, cfg, seeds: 2, secondsPerSeed: 30,
            maxGenerations: 5);
        Assert.Equal(2, report.Scores.Count);
        Assert.True(report.Best >= report.Worst - 1e-9);
        Assert.True(report.RuntimeSeconds > 0);
    }
}
