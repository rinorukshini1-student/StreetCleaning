using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.LocalSearch.Alns;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class AlnsTests
{
    private static LocalSolution SeedFromRouteFirst(SolverContext ctx, RouteGeometry geo)
    {
        SplitResult split = new RouteFirstConstructor(ctx).Construct(includeOptionals: true);
        return LocalSolution.FromSplit(ctx, geo, split);
    }

    private static AlnsOptimizer NewAlns(SolverContext ctx, int seed, out RouteGeometry geo)
    {
        var cfg = SolverConfig.Default();
        cfg.Seed = seed;
        geo = new RouteGeometry(ctx.Instance, ctx.ShortestPaths, ctx.Catalog);
        return new AlnsOptimizer(ctx, cfg, new Rng(seed), new VndOptimizer());
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void Alns_Keeps_Mandatory_Feasible_And_Never_Worsens(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var alns = NewAlns(ctx, 7, out var geo);

        var seed = SeedFromRouteFirst(ctx, geo);
        double seedObj = seed.Objective();

        using var budget = TimeBudget.FromSeconds(60);
        LocalSolution best = alns.Optimize(seed, budget, 120);

        Assert.True(best.AllMandatoryServed());
        Assert.True(best.Objective() >= seedObj - 1e-9,
            $"ALNS {best.Objective()} fell below seed {seedObj}");

        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, best.ToSplitResult());
        var report = new Validator(inst, ctx.Graph).Validate(solution);
        Assert.True(report.IsValid, report.Format());
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_b.txt")]
    public void Alns_Is_Deterministic_For_Fixed_Seed(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);

        double Run()
        {
            var alns = NewAlns(ctx, 42, out var geo);
            var seed = SeedFromRouteFirst(ctx, geo);
            using var budget = TimeBudget.FromSeconds(60);
            return alns.Optimize(seed, budget, 80).Objective();
        }

        Assert.Equal(Run(), Run(), 9);
    }

    [Fact]
    public void Alns_Internal_Aggregates_Match_Official_Evaluator()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var alns = NewAlns(ctx, 5, out var geo);

        var seed = SeedFromRouteFirst(ctx, geo);
        using var budget = TimeBudget.FromSeconds(60);
        LocalSolution best = alns.Optimize(seed, budget, 100);

        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, best.ToSplitResult());
        var official = Core.Scoring.Evaluator.Evaluate(solution);
        Assert.Equal(official.Score, best.Score().Score, 6);
    }

    [Fact]
    public void Destroy_Then_Repair_Restores_All_Mandatory()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);
        var rng = new Rng(1);

        var sol = SeedFromRouteFirst(ctx, geo);
        new VndOptimizer().Optimize(sol, TimeBudget.FromSeconds(30));

        var removed = new List<int>();
        new RandomRemoval().Destroy(sol, 12, rng, removed);
        new RegretRepair(3, "regret3").Repair(sol, removed, rng);

        Assert.True(sol.AllMandatoryServed());
        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, sol.ToSplitResult());
        Assert.True(new Validator(inst, ctx.Graph).Validate(solution).IsValid);
    }
}
