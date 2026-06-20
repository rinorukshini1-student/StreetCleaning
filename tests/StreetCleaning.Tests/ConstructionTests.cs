using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Tours;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class ConstructionTests
{
    [Theory]
    [InlineData(ConstructionStrategy.RuralPostman)]
    [InlineData(ConstructionStrategy.NearestTask)]
    [InlineData(ConstructionStrategy.RandomizedGreedy)]
    [InlineData(ConstructionStrategy.RegretInsertion)]
    [InlineData(ConstructionStrategy.FarthestInsertion)]
    [InlineData(ConstructionStrategy.SavingsBased)]
    [InlineData(ConstructionStrategy.CoverageFirst)]
    [InlineData(ConstructionStrategy.EfficiencyFirst)]
    [InlineData(ConstructionStrategy.DifficultMandatoryFirst)]
    [InlineData(ConstructionStrategy.VehicleScarcityFirst)]
    [InlineData(ConstructionStrategy.ClusterFirst)]
    public void Every_Strategy_Builds_Valid_Solution_On_TrainN(ConstructionStrategy strategy)
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var generator = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, new Rng(1));
        var pipeline = new ConstructionPipeline(ctx);

        var tour = generator.Build(strategy);
        Assert.True(tour.ContainsAllMandatory(inst));
        Assert.True(tour.HasNoDuplicates());

        var result = pipeline.Run(tour);
        var report = new Validator(inst, ctx.Graph).Validate(result.Solution);

        Assert.True(report.IsValid, $"{strategy}: {report.Format()}");
        Assert.True(report.OfficialScore > 0);
    }

    [Fact]
    public void Generated_Tours_Always_Contain_All_Mandatory()
    {
        var inst = TestData.LoadDataset("train_a.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var generator = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, new Rng(5));

        foreach (var tour in generator.GenerateDiverse(11))
        {
            Assert.True(tour.ContainsAllMandatory(inst));
            Assert.True(tour.HasNoDuplicates());
        }
    }

    [Fact]
    public void Construction_Is_Deterministic_For_Seed()
    {
        var inst = TestData.LoadDataset("train_b.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);

        string Build(int seed)
        {
            var gen = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, new Rng(seed));
            return gen.Build(ConstructionStrategy.RandomizedGreedy).ToString();
        }

        Assert.Equal(Build(99), Build(99));
    }

    [Theory]
    [InlineData("train_a.txt")]
    [InlineData("train_b.txt")]
    [InlineData("train_n.txt")]
    public void Pipeline_Produces_Feasible_Valid_Solution_On_All_Training_Instances(string file)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var generator = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, new Rng(7));
        var pipeline = new ConstructionPipeline(ctx);

        var result = pipeline.Run(generator.Build(ConstructionStrategy.RuralPostman));
        var report = new Validator(inst, ctx.Graph).Validate(result.Solution);

        Assert.True(result.Feasible, $"{file}: split infeasible");
        Assert.True(report.IsValid, $"{file}: {report.Format()}");
    }

    [Fact]
    public void RouteFirst_Constructs_Feasible_Plan_For_Scarce_Large_Fleet()
    {
        // train_a has 9 heavy mandatory streets but only 2 Large vehicles (very tight).
        var inst = TestData.LoadDataset("train_a.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);

        var split = new RouteFirstConstructor(ctx).Construct(includeOptionals: true);
        Assert.True(split.Feasible);

        var solution = StreetCleaning.Core.Split.SolutionBuilder.FromSplit(
            inst, ctx.ShortestPaths, ctx.Catalog, split);
        var report = new Validator(inst, ctx.Graph).Validate(solution);
        Assert.True(report.IsValid, report.Format());
        // Every Large route must respect the time limit.
        Assert.All(split.Routes, r => Assert.True(r.Time <= inst.TimeLimit));
    }

    [Fact]
    public void Example_Construction_Is_Feasible_And_Covers_Mandatory()
    {
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        var generator = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, new Rng(1));
        var pipeline = new ConstructionPipeline(ctx);

        var result = pipeline.Run(generator.Build(ConstructionStrategy.RuralPostman));
        var report = new Validator(inst, ctx.Graph).Validate(result.Solution);

        Assert.True(report.IsValid, report.Format());
        Assert.True(result.Feasible);
    }
}
