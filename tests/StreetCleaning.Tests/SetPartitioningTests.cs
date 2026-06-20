using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.LocalSearch.Alns;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.SetPartitioning;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class SetPartitioningTests
{
    private static double OfficialScore(SolverContext ctx, SplitResult split)
    {
        var solution = SolutionBuilder.FromSplit(ctx.Instance, ctx.ShortestPaths, ctx.Catalog, split);
        return Evaluator.Evaluate(solution).Score;
    }

    private static SplitResult VndImproved(SolverContext ctx, RouteGeometry geo, SplitResult seed)
    {
        var ls = LocalSolution.FromSplit(ctx, geo, seed);
        new VndOptimizer().Optimize(ls, TimeBudget.FromSeconds(30));
        return ls.ToSplitResult();
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void SetPartitioning_Is_Valid_And_Not_Worse_Than_Incumbent(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);

        SplitResult incumbent = VndImproved(ctx, geo, new RouteFirstConstructor(ctx).Construct(includeOptionals: true));
        double incumbentScore = OfficialScore(ctx, incumbent);

        var pool = new RoutePool(inst, 50_000);
        pool.AddSolution(incumbent);

        using var budget = TimeBudget.FromSeconds(60);
        SplitResult? result = new SetPartitioningSolver(inst).Solve(pool, budget);
        Assert.NotNull(result);

        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, result!);
        var report = new Validator(inst, ctx.Graph).Validate(solution);
        Assert.True(report.IsValid, report.Format());
        Assert.True(OfficialScore(ctx, result!) >= incumbentScore - 1e-9);
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_b.txt")]
    public void SetPartitioning_Beats_Or_Equals_Every_Pooled_Solution(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);

        var pool = new RoutePool(inst, 50_000);
        double bestPooled = double.NegativeInfinity;

        // Several distinct feasible solutions via ALNS with different seeds.
        for (int seed = 1; seed <= 4; seed++)
        {
            var cfg = SolverConfig.Default();
            cfg.Seed = seed;
            var alns = new AlnsOptimizer(ctx, cfg, new Rng(seed), new VndOptimizer());
            var ls = LocalSolution.FromSplit(ctx, geo, new RouteFirstConstructor(ctx).Construct(includeOptionals: true));
            SplitResult sol = alns.Optimize(ls, TimeBudget.FromSeconds(20), 60).ToSplitResult();
            pool.AddSolution(sol);
            bestPooled = Math.Max(bestPooled, OfficialScore(ctx, sol));
        }

        using var budget = TimeBudget.FromSeconds(60);
        SplitResult? result = new SetPartitioningSolver(inst).Solve(pool, budget);
        Assert.NotNull(result);
        Assert.True(OfficialScore(ctx, result!) >= bestPooled - 1e-9,
            $"SP {OfficialScore(ctx, result!)} should be >= best pooled {bestPooled}");
    }

    [Fact]
    public void SetPartitioning_Respects_Fleet_Counts()
    {
        var inst = TestData.LoadDataset("train_b.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);

        var pool = new RoutePool(inst, 50_000);
        pool.AddSolution(VndImproved(ctx, geo, new RouteFirstConstructor(ctx).Construct(includeOptionals: true)));

        using var budget = TimeBudget.FromSeconds(60);
        SplitResult result = new SetPartitioningSolver(inst).Solve(pool, budget)!;

        int s = 0, m = 0, l = 0;
        foreach (SplitRoute r in result.Routes)
            switch (r.Type) { case VehicleType.Small: s++; break; case VehicleType.Medium: m++; break; case VehicleType.Large: l++; break; }

        Assert.True(s <= inst.SmallCount);
        Assert.True(m <= inst.MediumCount);
        Assert.True(l <= inst.LargeCount);
    }

    [Fact]
    public void SetPartitioning_Is_Deterministic()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);
        SplitResult seed = VndImproved(ctx, geo, new RouteFirstConstructor(ctx).Construct(includeOptionals: true));

        double Run()
        {
            var pool = new RoutePool(inst, 50_000);
            pool.AddSolution(seed);
            using var budget = TimeBudget.FromSeconds(60);
            return OfficialScore(ctx, new SetPartitioningSolver(inst).Solve(pool, budget)!);
        }

        Assert.Equal(Run(), Run(), 9);
    }
}
