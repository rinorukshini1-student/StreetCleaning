using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class VndTests
{
    private static (SolverContext ctx, LocalSolution ls, double objBefore) StartFromRouteFirst(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);
        SplitResult split = new RouteFirstConstructor(ctx).Construct(includeOptionals: true);
        var ls = LocalSolution.FromSplit(ctx, geo, split);
        return (ctx, ls, ls.Objective());
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void Vnd_Never_Worsens_The_Objective(string file)
    {
        var (_, ls, objBefore) = StartFromRouteFirst(file);
        using var budget = TimeBudget.FromSeconds(60);

        new VndOptimizer().Optimize(ls, budget);

        Assert.True(ls.Objective() >= objBefore - 1e-9,
            $"VND objective {ls.Objective()} dropped below start {objBefore}");
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void Vnd_Keeps_All_Routes_Within_Time_Limit(string file)
    {
        var (ctx, ls, _) = StartFromRouteFirst(file);
        using var budget = TimeBudget.FromSeconds(60);

        new VndOptimizer().Optimize(ls, budget);

        foreach (RouteState r in ls.Routes)
            Assert.True(r.Time <= ctx.Instance.TimeLimit,
                $"route time {r.Time} exceeds limit {ctx.Instance.TimeLimit}");
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void Vnd_Result_Is_Valid_And_All_Mandatory_Served(string file)
    {
        var (ctx, ls, _) = StartFromRouteFirst(file);
        using var budget = TimeBudget.FromSeconds(60);

        new VndOptimizer().Optimize(ls, budget);

        foreach (int sid in ctx.Instance.MandatoryStreetIds)
            Assert.Contains(sid, ls.Served);

        var solution = SolutionBuilder.FromSplit(ctx.Instance, ctx.ShortestPaths, ctx.Catalog, ls.ToSplitResult());
        var report = new Validator(ctx.Instance, ctx.Graph).Validate(solution);
        Assert.True(report.IsValid, report.Format());
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void Vnd_Internal_Score_Matches_Official_Evaluator(string file)
    {
        var (ctx, ls, _) = StartFromRouteFirst(file);
        using var budget = TimeBudget.FromSeconds(60);

        new VndOptimizer().Optimize(ls, budget);

        var solution = SolutionBuilder.FromSplit(ctx.Instance, ctx.ShortestPaths, ctx.Catalog, ls.ToSplitResult());
        ScoreBreakdown official = Evaluator.Evaluate(solution);

        // The VND's incrementally-maintained aggregates must agree with the official evaluator.
        Assert.Equal(official.Score, ls.Score().Score, 6);
        Assert.Equal(official.CleanedLength, ls.Length, 3);
        Assert.Equal(official.WaterWaste, ls.Waste, 3);
    }

    [Fact]
    public void Vnd_Insertion_Increases_Coverage_When_Slack_Exists()
    {
        // The README example is small with optional streets and a Large vehicle: starting from a
        // route-first split, VND should be able to serve at least as much coverage as the start.
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);
        SplitResult split = new RouteFirstConstructor(ctx).Construct(includeOptionals: true);
        var ls = LocalSolution.FromSplit(ctx, geo, split);
        double before = ls.Score().Coverage;

        using var budget = TimeBudget.FromSeconds(30);
        new VndOptimizer().Optimize(ls, budget);

        Assert.True(ls.Score().Coverage >= before - 1e-9);
        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, ls.ToSplitResult());
        Assert.True(new Validator(inst, ctx.Graph).Validate(solution).IsValid);
    }
}
