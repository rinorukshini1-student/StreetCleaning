using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Exact;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class ExactTests
{
    private static long BruteForceMinTime(RouteGeometry geo, List<OrientedTask> tasks)
    {
        int n = tasks.Count;
        long best = long.MaxValue;
        var used = new bool[n];
        var seq = new List<OrientedTask>(n);

        void Rec()
        {
            if (seq.Count == n)
            {
                best = Math.Min(best, geo.RouteTime(seq));
                return;
            }
            for (int i = 0; i < n; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                int sid = tasks[i].StreetId;
                seq.Add(new OrientedTask(sid, true));
                Rec();
                seq.RemoveAt(seq.Count - 1);
                if (geo.Catalog.CanReverse(sid))
                {
                    seq.Add(new OrientedTask(sid, false));
                    Rec();
                    seq.RemoveAt(seq.Count - 1);
                }
                used[i] = false;
            }
        }

        Rec();
        return best;
    }

    [Fact]
    public void HeldKarp_Matches_BruteForce_Optimum()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);

        var tasks = ctx.Catalog.CleanableStreetIds.Take(6)
            .Select(sid => ctx.Catalog.DefaultTask(sid)).ToList();

        long brute = BruteForceMinTime(geo, tasks);
        var result = new ExactRouteOptimizer(geo, 14).Optimize(tasks);

        Assert.NotNull(result);
        Assert.Equal(brute, result!.Value.time);
        // The returned order is a permutation of the same street set.
        Assert.Equal(tasks.Select(t => t.StreetId).OrderBy(x => x),
                     result.Value.order.Select(t => t.StreetId).OrderBy(x => x));
    }

    [Fact]
    public void HeldKarp_Returns_Null_Outside_Size_Range()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);
        var opt = new ExactRouteOptimizer(geo, 4);

        Assert.Null(opt.Optimize(new List<OrientedTask> { ctx.Catalog.DefaultTask(ctx.Catalog.CleanableStreetIds[0]) }));
        var tooMany = ctx.Catalog.CleanableStreetIds.Take(6).Select(ctx.Catalog.DefaultTask).ToList();
        Assert.Null(opt.Optimize(tooMany)); // 6 > maxTasks (4)
    }

    [Theory]
    [InlineData("train_n.txt")]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    public void ExactImprovement_Preserves_Feasibility_And_Does_Not_Worsen(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);

        SplitResult seed = new RouteFirstConstructor(ctx).Construct(includeOptionals: true);
        var ls = LocalSolution.FromSplit(ctx, geo, seed);
        new VndOptimizer().Optimize(ls, TimeBudget.FromSeconds(30));
        double before = ls.Objective();

        var exact = new ExactImprovement(geo, new VndOptimizer(), 14);
        exact.Improve(ls, TimeBudget.FromSeconds(30));

        Assert.True(ls.AllMandatoryServed());
        Assert.True(ls.Objective() >= before - 1e-9);
        foreach (RouteState r in ls.Routes)
            Assert.True(r.Time <= inst.TimeLimit);

        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, ls.ToSplitResult());
        Assert.True(new Validator(inst, ctx.Graph).Validate(solution).IsValid);
    }

    [Fact]
    public void Exact_Reorder_Never_Increases_Route_Time()
    {
        var inst = TestData.LoadDataset("train_b.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var geo = new RouteGeometry(inst, ctx.ShortestPaths, ctx.Catalog);
        var opt = new ExactRouteOptimizer(geo, 14);

        SplitResult seed = new RouteFirstConstructor(ctx).Construct(includeOptionals: true);
        foreach (SplitRoute r in seed.Routes)
        {
            if (r.Tasks.Count is < 2 or > 14) continue;
            var res = opt.Optimize(r.Tasks);
            Assert.NotNull(res);
            Assert.True(res!.Value.time <= r.Time);
        }
    }
}
