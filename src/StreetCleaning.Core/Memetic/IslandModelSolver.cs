using StreetCleaning.Core.Exact;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.LocalSearch.Alns;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.SetPartitioning;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Core.Memetic;

/// <summary>
/// Coarse-grained parallel island model. Several independent memetic searches (islands) run
/// concurrently in <see cref="MemeticSolver.IslandWorker"/> mode (evolution + VND education only),
/// each with its own RNG stream, sharing the read-only <see cref="SolverContext"/>. Between rounds
/// the best distinct individuals migrate into every island's initial population. After the island
/// phase, the coordinator runs global ALNS, cross-island set partitioning on the merged route pool,
/// exact per-route improvement, and final validation — stronger recombination than ring exchange
/// because it can combine the best routes discovered on any island. Deterministic for a fixed seed
/// and worker count when run with a bounded generation count.
/// </summary>
public sealed class IslandModelSolver
{
    private const double IslandEvolutionFraction = 0.75;
    private const double GlobalAlnsFraction = 0.10;
    private const double GlobalSpFraction = 0.10;

    private readonly SolverContext _ctx;
    private readonly SolverConfig _cfg;
    private readonly ILogger _logger;
    private readonly RouteGeometry _geo;
    private readonly VndOptimizer _vnd;
    private readonly AlnsOptimizer _alns;
    private readonly ExactImprovement _exact;

    public IslandModelSolver(SolverContext ctx, SolverConfig cfg, ILogger? logger = null)
    {
        _ctx = ctx;
        _cfg = cfg;
        _logger = logger ?? NullLogger.Instance;
        _geo = new RouteGeometry(ctx.Instance, ctx.ShortestPaths, ctx.Catalog);
        _vnd = new VndOptimizer(ctx.CandidateLists, cfg.VndMaxIterations);
        var rng = new Rng(cfg.Seed);
        _alns = new AlnsOptimizer(ctx, cfg, rng, _vnd);
        _exact = new ExactImprovement(_geo, _vnd, cfg.ExactMaxRouteTasks);
    }

    public MemeticResult Solve(TimeBudget budget, int maxGenerations = int.MaxValue,
        SearchProfiler? profiler = null)
    {
        int islands = Math.Max(1, _cfg.WorkerCount);
        if (islands == 1)
        {
            using (profiler?.Measure("memetic"))
                return new MemeticSolver(_ctx, _cfg, _logger).Solve(budget, maxGenerations);
        }

        bool bounded = maxGenerations != int.MaxValue;
        int rounds = bounded ? 1 : Math.Max(1, _cfg.IslandMigrationRounds);

        double total = budget.Remaining.TotalSeconds;
        using var evoBudget = budget.Slice(total * IslandEvolutionFraction);

        var pool = new RoutePool(_ctx.Instance, _cfg.RoutePoolLimit * islands);
        var eliteAccum = new List<Individual>();
        long evaluations = 0;
        int generations = 0;
        Individual? best = null;
        var migrants = new List<Individual>();

        for (int round = 0; round < rounds && !evoBudget.IsExpired; round++)
        {
            double roundSeconds = evoBudget.Remaining.TotalSeconds / (rounds - round);
            using var roundBudget = evoBudget.Slice(roundSeconds);
            IReadOnlyList<Individual> immigrants = migrants;

            var results = new MemeticResult[islands];
            using (profiler?.Measure($"island_round_{round + 1}"))
            {
                Parallel.For(0, islands, k =>
                {
                    IslandProfile profile = IslandProfiles.ForIsland(k);
                    SolverConfig icfg = IslandProfiles.Apply(
                        _cfg.CloneWithSeed(_cfg.Seed + 1 + round * 7919 + k * 104729), profile);
                    var solver = new MemeticSolver(_ctx, icfg, NullLogger.Instance);
                    results[k] = solver.Solve(roundBudget, maxGenerations, immigrants,
                        islandWorker: true, profile);
                });
            }

            var candidates = new List<Individual>();
            foreach (MemeticResult res in results)
            {
                evaluations += res.Evaluations;
                generations += res.Generations;
                pool.AddSolution(res.Best.Split);
                candidates.Add(res.Best);
                eliteAccum.Add(res.Best);
                foreach (Individual e in res.Elite)
                {
                    pool.AddSolution(e.Split);
                    candidates.Add(e);
                }
                if (best is null || res.Best.Fitness > best.Fitness) best = res.Best;
            }

            migrants = TopDistinct(candidates, Math.Max(2, islands));
            _logger.Log(LogLevel.Debug,
                $"island round {round + 1}/{rounds}: best={best!.Fitness:F6} pool={pool.Count} migrants={migrants.Count}");
        }

        using (profiler?.Measure("global_polish"))
            best = GlobalPolish(pool, best, budget, ref evaluations);

        Solution solution = BuildAndValidate(best!);
        ScoreBreakdown score = Evaluator.Evaluate(solution);
        var elite = TopDistinct(eliteAccum, _cfg.ElitePoolLimit);
        _logger.Log(LogLevel.Info,
            $"island model done: islands={islands} rounds={rounds} evals={evaluations} best={score.Score:F6}");
        return new MemeticResult(best!, solution, score, generations, evaluations, elite);
    }

    /// <summary>Global ALNS → cross-island set partitioning → exact improvement on the incumbent.</summary>
    private Individual GlobalPolish(RoutePool pool, Individual? best, TimeBudget budget, ref long evaluations)
    {
        if (best is null) return new MemeticSolver(_ctx, _cfg, _logger).Solve(budget, maxGenerations: 5).Best;

        double total = budget.Remaining.TotalSeconds;

        // ---- global ALNS on the cross-island incumbent ---------------------------------
        using (var alnsBudget = budget.Slice(total * GlobalAlnsFraction))
        {
            if (!alnsBudget.IsExpired)
            {
                LocalSolution ls = LocalSolution.FromSplit(_ctx, _geo, best.Split);
                LocalSolution refined = _alns.Optimize(ls, alnsBudget, Math.Max(_cfg.AlnsIntensity * 4, 120));
                evaluations++;
                Individual cand = MakeIndividual(refined.ToSplitResult());
                if (cand.Fitness > best.Fitness + 1e-12)
                {
                    best = cand;
                    pool.AddSolution(best.Split);
                }
            }
        }

        // ---- global set-partitioning over the merged route pool ------------------------
        using (var spBudget = budget.Slice(Math.Min(budget.Remaining.TotalSeconds, total * GlobalSpFraction)))
        {
            SplitResult? recombined = new SetPartitioningSolver(_ctx.Instance).Solve(pool, spBudget);
            if (recombined is not null)
            {
                Individual cand = MakeIndividual(recombined);
                evaluations++;
                if (cand.Fitness > best.Fitness + 1e-12) best = cand;
            }
        }

        // ---- exact per-route improvement on the combined best ---------------------------
        if (!budget.IsExpired)
        {
            LocalSolution ls = LocalSolution.FromSplit(_ctx, _geo, best.Split);
            _exact.Improve(ls, budget);
            evaluations++;
            Individual cand = MakeIndividual(ls.ToSplitResult());
            if (cand.Fitness > best.Fitness + 1e-12) best = cand;
        }

        return best;
    }

    private Individual MakeIndividual(SplitResult split)
    {
        var tasks = new List<OrientedTask>();
        foreach (SplitRoute r in split.Routes) tasks.AddRange(r.Tasks);
        var present = new HashSet<int>(tasks.Select(t => t.StreetId));
        foreach (OrientedTask t in _ctx.Catalog.OptionalTasks)
            if (!present.Contains(t.StreetId)) tasks.Add(t);
        foreach (OrientedTask t in _ctx.Catalog.MandatoryTasks)
            if (!present.Contains(t.StreetId)) tasks.Add(t);

        double len = 0, waste = 0;
        int count = 0;
        foreach (SplitRoute r in split.Routes) { len += r.Length; waste += r.Waste; count += r.CleanedCount; }
        ScoreBreakdown score = Evaluator.FromTotals(_ctx.Instance, len, waste, count);
        return new Individual(new GiantTour(tasks), split, score, directFeasible: true);
    }

    private Solution BuildAndValidate(Individual best)
    {
        Solution solution = SolutionBuilder.FromSplit(_ctx.Instance, _ctx.ShortestPaths, _ctx.Catalog, best.Split);
        var report = new Validator(_ctx.Instance, _ctx.Graph).Validate(solution);
        if (report.IsValid) return solution;

        _logger.Log(LogLevel.Warn,
            $"island final solution invalid ({report.Errors.Count} error(s)); falling back to route-first");
        SplitResult fallback = new Construction.RouteFirstConstructor(_ctx).Construct(includeOptionals: true);
        return SolutionBuilder.FromSplit(_ctx.Instance, _ctx.ShortestPaths, _ctx.Catalog, fallback);
    }

    /// <summary>Highest-fitness individuals, deduplicated by served-set + rounded-fitness signature.</summary>
    private List<Individual> TopDistinct(List<Individual> candidates, int k)
    {
        var seen = new HashSet<long>();
        var result = new List<Individual>(k);
        foreach (Individual ind in candidates.OrderByDescending(c => c.Fitness))
        {
            if (result.Count >= k) break;
            if (seen.Add(Signature(ind))) result.Add(ind);
        }
        return result;
    }

    private static long Signature(Individual ind)
    {
        long h = 1469598103934665603L;
        foreach (SplitRoute route in ind.Split.Routes)
            foreach (OrientedTask t in route.Tasks)
            {
                h ^= (uint)t.StreetId;
                h *= 1099511628211L;
            }
        h ^= (long)Math.Round(ind.Fitness * 1e6);
        return h;
    }
}
