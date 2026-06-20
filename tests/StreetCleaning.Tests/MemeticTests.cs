using StreetCleaning.Core;
using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Memetic;
using StreetCleaning.Core.Tours;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class MemeticTests
{
    private static (SolverContext ctx, GiantTourGenerator gen, Rng rng) Setup(string file, int seed = 3)
    {
        var inst = TestData.LoadDataset(file);
        var ctx = SolverContext.Build(inst, prewarm: false);
        var rng = new Rng(seed);
        var gen = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, rng);
        return (ctx, gen, rng);
    }

    [Fact]
    public void OrderCrossover_Produces_Valid_Permutation()
    {
        var (ctx, gen, rng) = Setup("train_n.txt");
        var p1 = gen.Build(ConstructionStrategy.NearestTask);
        var p2 = gen.Build(ConstructionStrategy.CoverageFirst);

        var child = Operators.OrderCrossover(p1, p2, rng);

        Assert.Equal(p1.Count, child.Count);
        Assert.True(child.HasNoDuplicates());
        Assert.True(child.ContainsAllMandatory(ctx.Instance));
        // Same street set as the parents.
        Assert.Equal(p1.StreetIdSet(), child.StreetIdSet());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Mutations_Preserve_Street_Set(int kind)
    {
        var (ctx, gen, rng) = Setup("train_n.txt");
        var tour = gen.Build(ConstructionStrategy.RuralPostman);
        var before = tour.StreetIdSet();

        GiantTour mutated = kind switch
        {
            0 => Operators.Swap(tour, rng),
            1 => Operators.Relocate(tour, rng),
            2 => Operators.ReverseSegment(tour, ctx.Catalog, rng),
            _ => Operators.FlipOrientation(tour, ctx.Catalog, rng),
        };

        Assert.Equal(before, mutated.StreetIdSet());
        Assert.True(mutated.HasNoDuplicates());
    }

    [Fact]
    public void Distance_Is_Zero_For_Identical_And_Positive_For_Shuffled()
    {
        var (ctx, gen, rng) = Setup("train_n.txt");
        var ev = new TourEvaluator(ctx);
        var t = gen.Build(ConstructionStrategy.NearestTask);
        var a = ev.Evaluate(t);
        var b = ev.Evaluate(t.Clone());

        int sc = ctx.Instance.StreetCount;
        Assert.Equal(0.0, TourDistance.BrokenPairs(a, b, sc), 9);

        var shuffledTasks = new List<OrientedTask>(t.Tasks);
        rng.Shuffle(shuffledTasks);
        var c = ev.Evaluate(new GiantTour(shuffledTasks));
        Assert.True(TourDistance.BrokenPairs(a, c, sc) > 0);
    }

    [Fact]
    public void Population_Survivor_Selection_Trims_To_Size()
    {
        var (ctx, gen, rng) = Setup("train_n.txt");
        var cfg = SolverConfig.Default();
        var ev = new TourEvaluator(ctx);
        var pop = new Population(cfg, ctx.Instance.StreetCount, rng);
        foreach (var tour in gen.GenerateDiverse(20))
            pop.Add(ev.Evaluate(tour));

        pop.SurvivorSelection(8);
        Assert.Equal(8, pop.Count);
        Assert.NotNull(pop.Best);
    }

    [Fact]
    public void Memetic_Improves_Over_Construction_On_TrainN()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);

        // Construction baseline (best strategy via pipeline).
        var rng = new Rng(11);
        var gen = new GiantTourGenerator(inst, ctx.Catalog, ctx.ShortestPaths, rng);
        var pipeline = new ConstructionPipeline(ctx);
        double baseline = 0;
        foreach (var s in Enum.GetValues<ConstructionStrategy>())
            baseline = Math.Max(baseline, pipeline.Run(gen.Build(s)).Score.Score);

        var cfg = SolverConfig.Default();
        cfg.Seed = 11;
        var solver = new MemeticSolver(ctx, cfg);
        using var budget = TimeBudget.FromSeconds(600);
        var result = solver.Solve(budget, maxGenerations: 40);

        var report = new Validator(inst, ctx.Graph).Validate(result.Solution);
        Assert.True(report.IsValid, report.Format());
        Assert.True(result.Score.Score >= baseline - 1e-9,
            $"memetic {result.Score.Score} should be >= construction {baseline}");
    }

    [Fact]
    public void Memetic_Is_Deterministic_For_Fixed_Seed_And_Generations()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);

        double Run()
        {
            var cfg = SolverConfig.Default();
            cfg.Seed = 99;
            var solver = new MemeticSolver(ctx, cfg);
            using var budget = TimeBudget.FromSeconds(600);
            return solver.Solve(budget, maxGenerations: 15).Score.Score;
        }

        Assert.Equal(Run(), Run(), 9);
    }
}
