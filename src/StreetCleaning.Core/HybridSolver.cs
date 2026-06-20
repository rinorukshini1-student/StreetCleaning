using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Memetic;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Scoring;

namespace StreetCleaning.Core;

/// <summary>
/// Production entry point for the full Hybrid Memetic Search pipeline (Section 28). Classifies
/// the instance, tunes configuration automatically, builds a size-appropriate
/// <see cref="SolverContext"/> (with optional candidate lists on large instances), and delegates
/// to the parallel island model. Optional profiling reports per-phase timings and memory.
/// </summary>
public sealed class HybridSolver
{
    private readonly Instance _instance;
    private readonly SolverConfig _cfg;
    private readonly ILogger _logger;

    public HybridSolver(Instance instance, SolverConfig cfg, ILogger? logger = null)
    {
        _instance = instance;
        _cfg = cfg;
        _logger = logger ?? NullLogger.Instance;
    }

    public InstanceSizeClass SizeClass => _cfg.Classify(_instance.StreetCount);

    public MemeticResult Solve(TimeBudget budget, int maxGenerations = int.MaxValue)
    {
        SolverConfig tuned = AdaptiveConfig.Tune(_instance, _cfg);
        bool prewarm = AdaptiveConfig.ShouldPrewarmShortestPaths(SizeClass);
        int candSize = AdaptiveConfig.CandidateListSize(_instance, tuned);

        SearchProfiler? profiler = tuned.EnableProfiling ? new SearchProfiler() : null;

        _logger.Log(LogLevel.Info,
            $"hybrid solve: size={SizeClass} streets={_instance.StreetCount} " +
            $"workers={tuned.WorkerCount} time={budget.Remaining.TotalSeconds:F1}s " +
            $"clustering={AdaptiveConfig.UseClustering(_instance, tuned)} " +
            $"candidates={candSize}");

        var ctx = SolverContext.Build(_instance, prewarm, candSize);
        MemeticResult result;
        using (profiler?.Measure("total"))
            result = new IslandModelSolver(ctx, tuned, _logger).Solve(budget, maxGenerations, profiler);

        SearchProfile? profile = profiler?.Finish();
        if (profile is null) return result;

        return new MemeticResult(result.Best, result.Solution, result.Score,
            result.Generations, result.Evaluations, result.Elite, profile);
    }
}

/// <summary>Outcome of a multi-seed benchmark run (Section 27).</summary>
public sealed class BenchmarkReport
{
    public BenchmarkReport(string instanceName, IReadOnlyList<double> scores, double runtimeSeconds,
        long evaluations, int generations, long peakMemoryBytes = 0)
    {
        InstanceName = instanceName;
        Scores = scores;
        RuntimeSeconds = runtimeSeconds;
        Evaluations = evaluations;
        Generations = generations;
        PeakMemoryBytes = peakMemoryBytes;
    }

    public string InstanceName { get; }
    public IReadOnlyList<double> Scores { get; }
    public double Best => Scores.Count > 0 ? Scores.Max() : 0;
    public double Average => Scores.Count > 0 ? Scores.Average() : 0;
    public double Worst => Scores.Count > 0 ? Scores.Min() : 0;
    public double RuntimeSeconds { get; }
    public long Evaluations { get; }
    public int Generations { get; }
    public long PeakMemoryBytes { get; }
}

/// <summary>Runs the hybrid solver across multiple random seeds and aggregates scores.</summary>
public sealed class BenchmarkRunner
{
    public static BenchmarkReport Run(Instance instance, SolverConfig baseCfg, int seeds,
        double secondsPerSeed, ILogger? logger = null, int maxGenerations = int.MaxValue)
    {
        var loggerImpl = logger ?? NullLogger.Instance;
        var scores = new List<double>(seeds);
        long evals = 0;
        int gens = 0;
        long peakMem = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();

        for (int s = 0; s < seeds; s++)
        {
            SolverConfig cfg = baseCfg.CloneWithSeed(baseCfg.Seed + s * 9973);
            var solver = new HybridSolver(instance, cfg, NullLogger.Instance);
            using var budget = TimeBudget.FromSeconds(secondsPerSeed);
            MemeticResult res = solver.Solve(budget, maxGenerations);
            scores.Add(res.Score.Score);
            evals += res.Evaluations;
            gens += res.Generations;
            if (res.Profile is not null)
                peakMem = Math.Max(peakMem, res.Profile.PeakMemoryBytes);
            loggerImpl.Log(LogLevel.Info,
                $"benchmark seed {cfg.Seed}: score={res.Score.Score:F6}");
        }

        sw.Stop();
        return new BenchmarkReport(instance.Name, scores, sw.Elapsed.TotalSeconds, evals, gens, peakMem);
    }
}
