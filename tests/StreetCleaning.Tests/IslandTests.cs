using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Memetic;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class IslandTests
{
    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void IslandModel_Is_Valid_And_Beats_Construction(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);

        var rng = new Rng(11);
        var gen = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, rng);
        var pipeline = new ConstructionPipeline(ctx);
        double baseline = 0;
        foreach (var s in Enum.GetValues<ConstructionStrategy>())
            baseline = Math.Max(baseline, pipeline.Run(gen.Build(s)).Score.Score);

        var cfg = SolverConfig.Default();
        cfg.Seed = 11;
        cfg.WorkerCount = 4;
        cfg.IslandMigrationRounds = 1;
        var solver = new IslandModelSolver(ctx, cfg);
        using var budget = TimeBudget.FromSeconds(60);
        var result = solver.Solve(budget, maxGenerations: 12);

        var report = new Validator(inst, ctx.Graph).Validate(result.Solution);
        Assert.True(report.IsValid, report.Format());
        Assert.True(result.Score.Score >= baseline - 1e-9,
            $"island {result.Score.Score} should be >= construction {baseline}");
    }

    [Fact]
    public void IslandModel_Is_Deterministic_For_Fixed_Seed_And_Workers()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);

        double Run()
        {
            var cfg = SolverConfig.Default();
            cfg.Seed = 77;
            cfg.WorkerCount = 4;
            cfg.IslandMigrationRounds = 1;
            var solver = new IslandModelSolver(ctx, cfg);
            using var budget = TimeBudget.FromSeconds(60);
            return solver.Solve(budget, maxGenerations: 8).Score.Score;
        }

        Assert.Equal(Run(), Run(), 9);
    }

    [Fact]
    public void IslandModel_Single_Worker_Matches_MemeticSolver()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);

        var cfgA = SolverConfig.Default();
        cfgA.Seed = 5;
        cfgA.WorkerCount = 1;
        using var b1 = TimeBudget.FromSeconds(60);
        double island = new IslandModelSolver(ctx, cfgA).Solve(b1, maxGenerations: 8).Score.Score;

        var cfgB = SolverConfig.Default();
        cfgB.Seed = 5;
        using var b2 = TimeBudget.FromSeconds(60);
        double single = new MemeticSolver(ctx, cfgB).Solve(b2, maxGenerations: 8).Score.Score;

        Assert.Equal(single, island, 9);
    }

    [Fact]
    public void IslandModel_MultiWorker_Is_Valid()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);

        var cfg = SolverConfig.Default();
        cfg.Seed = 3;
        cfg.WorkerCount = 2;
        cfg.IslandMigrationRounds = 1;
        using var budget = TimeBudget.FromSeconds(30);
        var result = new IslandModelSolver(ctx, cfg).Solve(budget, maxGenerations: 6);

        Assert.True(new Validator(inst, ctx.Graph).Validate(result.Solution).IsValid);
        Assert.True(result.Evaluations > 0);
    }
}
