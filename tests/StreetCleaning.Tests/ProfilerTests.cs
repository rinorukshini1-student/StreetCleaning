using StreetCleaning.Core;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;

namespace StreetCleaning.Tests;

public class ProfilerTests
{
    [Fact]
    public void SearchProfiler_Records_Section_Timings()
    {
        var profiler = new SearchProfiler();
        using (profiler.Measure("phase_a"))
            Thread.Sleep(10);
        using (profiler.Measure("phase_b"))
            Thread.Sleep(5);

        SearchProfile profile = profiler.Finish();
        Assert.True(profile.SectionSeconds.ContainsKey("phase_a"));
        Assert.True(profile.SectionSeconds["phase_a"] >= 0.005);
        Assert.True(profile.TotalSeconds > 0);
        Assert.True(profile.PeakMemoryBytes > 0);
    }

    [Fact]
    public void SolverPresets_Large_Has_Candidate_Lists_And_Low_Vnd_Cap()
    {
        var cfg = SolverPresets.Large();
        Assert.Equal(20, cfg.CandidateListSize);
        Assert.True(cfg.VndMaxIterations <= 10_000);
        Assert.True(cfg.RoutePoolLimit <= 10_000);
    }

    [Fact]
    public void TaskCandidateLists_Builds_Neighbours_For_Each_Street()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var ctx = SolverContext.Build(inst, prewarm: false);
        var lists = TaskCandidateLists.Build(inst, ctx.Catalog, ctx.ShortestPaths, k: 5);
        Assert.NotNull(lists);
        Assert.True(lists!.IsEnabled);
        foreach (int sid in ctx.Catalog.CleanableStreetIds)
            Assert.True(lists.Neighbors(sid).Length <= 5);
    }

    [Fact]
    public void AdaptiveConfig_Auto_Enables_Candidates_For_Large_Class()
    {
        var inst = TestData.LoadDataset("train_n.txt");
        var cfg = SolverConfig.Default();
        cfg.LargeInstanceMinStreets = 10; // force large classification for train_n
        Assert.Equal(20, AdaptiveConfig.CandidateListSize(inst, cfg));
    }

    [Theory]
    [InlineData("train_n.txt")]
    public void HybridSolver_Profiling_Attaches_Profile(string file)
    {
        var inst = TestData.LoadDataset(file);
        var cfg = SolverConfig.Default();
        cfg.Seed = 3;
        cfg.WorkerCount = 1;
        cfg.EnableProfiling = true;
        using var budget = TimeBudget.FromSeconds(30);
        var result = new HybridSolver(inst, cfg).Solve(budget, maxGenerations: 4);
        Assert.NotNull(result.Profile);
        Assert.True(result.Profile!.SectionSeconds.Count > 0);
    }
}
