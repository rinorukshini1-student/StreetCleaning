using StreetCleaning.Core;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class SplitTests
{
    [Fact]
    public void Splits_Mandatory_Tour_With_Zero_Waste()
    {
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        var tour = new GiantTour(new List<OrientedTask> { new(0, true), new(2, true), new(5, true) });

        var split = new HeterogeneousSplit(inst, ctx.ShortestPaths, ctx.Catalog).Run(tour);

        Assert.True(split.Feasible);
        // Optimal assignment uses Small/Medium/Large so no water is wasted.
        Assert.Equal(0.0, split.Routes.Sum(r => r.Waste), 6);
        Assert.Equal(3, split.Routes.Sum(r => r.CleanedCount));
    }

    [Fact]
    public void Split_Respects_Fleet_Composition()
    {
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        var tour = new GiantTour(new List<OrientedTask> { new(0, true), new(2, true), new(5, true) });

        var split = new HeterogeneousSplit(inst, ctx.ShortestPaths, ctx.Catalog).Run(tour);

        Assert.True(split.Routes.Count(r => r.Type == VehicleType.Small) <= inst.SmallCount);
        Assert.True(split.Routes.Count(r => r.Type == VehicleType.Medium) <= inst.MediumCount);
        Assert.True(split.Routes.Count(r => r.Type == VehicleType.Large) <= inst.LargeCount);
        // Street 5 (req 30) must be cleaned by a Large vehicle.
        Assert.Contains(split.Routes, r => r.Type == VehicleType.Large && r.Tasks.Any(t => t.StreetId == 5));
    }

    [Fact]
    public void Built_Solution_Validates_And_Covers_Mandatory()
    {
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        var tour = new GiantTour(new List<OrientedTask> { new(0, true), new(2, true), new(5, true) });

        var split = new HeterogeneousSplit(inst, ctx.ShortestPaths, ctx.Catalog).Run(tour);
        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, split);
        var report = new Validator(inst, ctx.Graph).Validate(solution);

        Assert.True(report.IsValid, report.Format());
        // mandatory coverage => no MandatoryNotCleaned errors (already implied by IsValid)
        Assert.Equal(750.0, report.Score.CleanedLength, 6);
    }

    [Fact]
    public void Split_Skips_Optionals_But_Covers_All_Mandatory()
    {
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        var splitter = new HeterogeneousSplit(inst, ctx.ShortestPaths, ctx.Catalog);

        // Full set (all cleanable streets, default orientation).
        var full = new List<OrientedTask>();
        foreach (var t in ctx.Catalog.MandatoryTasks) full.Add(t);
        foreach (var t in ctx.Catalog.OptionalTasks) full.Add(t);
        var fullSplit = splitter.Run(new GiantTour(full));

        // Mandatory-only baseline.
        var mand = new GiantTour(ctx.Catalog.MandatoryTasks.ToList());
        var mandSplit = splitter.Run(mand);

        Assert.True(fullSplit.Feasible);
        Assert.True(fullSplit.ServedTaskCount <= fullSplit.TotalTaskCount);
        // Skipping is optional, so the optimum is at least as good as serving mandatory only.
        Assert.True(fullSplit.Value >= mandSplit.Value - 1e-9);

        // All mandatory streets must appear in some route.
        var served = fullSplit.Routes.SelectMany(r => r.Tasks).Select(t => t.StreetId).ToHashSet();
        foreach (int sid in inst.MandatoryStreetIds)
            Assert.Contains(sid, served);
    }

    [Fact]
    public void Backward_Orientation_Produces_Valid_Path()
    {
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        // Street 2 (1<->2) oriented backward: entry 2, exit 1.
        var tour = new GiantTour(new List<OrientedTask> { new(0, true), new(2, false), new(5, true) });

        var split = new HeterogeneousSplit(inst, ctx.ShortestPaths, ctx.Catalog).Run(tour);
        var solution = SolutionBuilder.FromSplit(inst, ctx.ShortestPaths, ctx.Catalog, split);
        var report = new Validator(inst, ctx.Graph).Validate(solution);

        Assert.True(report.IsValid, report.Format());
    }
}
