using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Exact;
using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.LocalSearch.Alns;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Validation;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.SetPartitioning;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Memetic;

public sealed class MemeticResult
{
    public MemeticResult(Individual best, Solution solution, ScoreBreakdown score,
        int generations, long evaluations, IReadOnlyList<Individual> elite,
        SearchProfile? profile = null)
    {
        Best = best;
        Solution = solution;
        Score = score;
        Generations = generations;
        Evaluations = evaluations;
        Elite = elite;
        Profile = profile;
    }

    public Individual Best { get; }
    public Solution Solution { get; }
    public ScoreBreakdown Score { get; }
    public int Generations { get; }
    public long Evaluations { get; }
    public IReadOnlyList<Individual> Elite { get; }
    public SearchProfile? Profile { get; }
}

/// <summary>
/// Hybrid memetic search: a diversity-managed population evolved with Order Crossover and
/// mutation, every offspring "educated" by local search and evaluated through the Modified
/// Heterogeneous Split. An elite pool retains the best distinct solutions; stagnation triggers
/// a diversification restart. The whole run is bounded by a <see cref="TimeBudget"/>.
/// </summary>
public sealed class MemeticSolver
{
    private readonly SolverContext _ctx;
    private readonly SolverConfig _cfg;
    private readonly ILogger _logger;

    private readonly TourEvaluator _evaluator;
    private readonly GiantTourGenerator _generator;
    private readonly ConstructionPipeline _pipeline;
    private readonly Education _education;
    private readonly RouteGeometry _geo;
    private readonly VndOptimizer _vnd;
    private readonly AlnsOptimizer _alns;
    private readonly ExactImprovement _exact;
    private readonly Rng _rng;

    private const double EvolutionBudgetFraction = 0.6;
    private const double SetPartitioningBudgetFraction = 0.15;

    private Individual _globalBest = null!;
    private long _evaluations;

    public MemeticSolver(SolverContext ctx, SolverConfig cfg, ILogger? logger = null)
    {
        _ctx = ctx;
        _cfg = cfg;
        _logger = logger ?? NullLogger.Instance;
        _rng = new Rng(cfg.Seed);
        _evaluator = new TourEvaluator(ctx);
        _generator = new GiantTourGenerator(ctx.Instance, ctx.Catalog, ctx.ShortestPaths, _rng);
        _pipeline = new ConstructionPipeline(ctx);
        _education = new Education(ctx, _evaluator, _rng, cfg.EducationIntensity, cfg.VndMaxIterations);
        _geo = new RouteGeometry(ctx.Instance, ctx.ShortestPaths, ctx.Catalog);
        _vnd = new VndOptimizer(ctx.CandidateLists, cfg.VndMaxIterations);
        _alns = new AlnsOptimizer(ctx, cfg, _rng, _vnd);
        _exact = new ExactImprovement(_geo, _vnd, cfg.ExactMaxRouteTasks);
    }

    /// <param name="islandWorker">When true, runs only the evolutionary core (education/VND).
    /// Global intensification is deferred to <see cref="IslandModelSolver"/>.</param>
    public MemeticResult Solve(TimeBudget budget, int maxGenerations = int.MaxValue,
        IReadOnlyList<Individual>? immigrants = null, bool islandWorker = false,
        IslandProfile profile = IslandProfile.Balanced)
    {
        int streetCount = _ctx.Instance.StreetCount;
        var population = new Population(_cfg, streetCount, _rng);
        var elite = new ElitePool(_cfg.ElitePoolLimit, streetCount);

        // Island workers spend the whole slice on evolution; the coordinator reserves budget for
        // global ALNS / set-partitioning / exact improvement after all islands finish.
        double totalSeconds = budget.Remaining.TotalSeconds;
        using var evoBudget = islandWorker
            ? budget
            : budget.Slice(totalSeconds * EvolutionBudgetFraction);

        // ---- initial population ---------------------------------------------------------
        // Seed through the construction pipeline so each strategy contributes its best feasible
        // (possibly capacity-grouped / route-first repaired) effective tour, then fill with raw
        // diverse tours. This guarantees the memetic never starts below the construction quality.
        var strategies = ProfileStrategies(profile);
        foreach (var strategy in strategies)
        {
            if (evoBudget.IsExpired) break;
            var raw = _generator.Build(strategy, includeAllOptionals: true);
            ConstructionResult res = _pipeline.Run(raw);
            Admit(population, elite, _education.Improve(Eval(res.Tour), evoBudget));
        }

        for (int i = strategies.Length; i < _cfg.PopulationSize && !evoBudget.IsExpired; i++)
        {
            var raw = _generator.Build(strategies[i % strategies.Length], includeAllOptionals: true);
            Admit(population, elite, _education.Improve(Eval(raw), evoBudget));
        }

        // Route-first seed (guarantees a strong feasible anchor for scarce-fleet instances).
        Admit(population, elite, Eval(RouteFirstSeedTour()));

        // Immigrants from sibling islands (already feasible local optima) enrich the gene pool.
        if (immigrants is not null)
            foreach (Individual imm in immigrants)
                Admit(population, elite, imm);

        int generation = 0;
        int lastImprovement = 0;
        double bestFitness = _globalBest.Fitness;

        // ---- evolutionary loop ----------------------------------------------------------
        while (!evoBudget.IsExpired && generation < maxGenerations)
        {
            population.RecomputeBiasedFitness();

            for (int off = 0; off < _cfg.OffspringPerGeneration && !evoBudget.IsExpired; off++)
            {
                Individual p1 = population.SelectParent();
                Individual p2 = population.SelectParent();
                GiantTour child = Operators.OrderCrossover(p1.Tour, p2.Tour, _rng);
                if (_rng.NextBool(_cfg.MutationRate))
                    child = Operators.Mutate(child, _ctx.Catalog, _rng);

                Individual offspring = _education.Improve(Eval(child), evoBudget);
                Admit(population, elite, offspring);
            }

            population.SurvivorSelection(_cfg.PopulationSize);
            generation++;

            // Periodic ALNS intensification of the incumbent best.
            if (_cfg.AlnsFrequency > 0 && generation % _cfg.AlnsFrequency == 0 && !evoBudget.IsExpired)
                RefineWithAlns(population, elite, evoBudget, _cfg.AlnsIntensity);

            if (_globalBest.Fitness > bestFitness + 1e-9)
            {
                bestFitness = _globalBest.Fitness;
                lastImprovement = generation;
            }
            else if (generation - lastImprovement >= _cfg.StagnationThreshold)
            {
                Diversify(population, elite, evoBudget);
                lastImprovement = generation;
                _logger.Log(LogLevel.Debug, $"gen {generation}: diversification restart (best={bestFitness:F6})");
            }
        }

        if (!islandWorker)
        {
            // ---- dedicated ALNS polish on the reserved budget tail -----------------------
            bool bounded = maxGenerations != int.MaxValue;
            using (var alnsBudget = budget.Slice(Math.Max(0, budget.Remaining.TotalSeconds - totalSeconds * SetPartitioningBudgetFraction)))
            {
                int polishIters = Math.Max(_cfg.AlnsIntensity * 4, 200);
                do
                {
                    double before = _globalBest.Fitness;
                    RefineWithAlns(population, elite, alnsBudget, polishIters);
                    if (bounded) break;
                    if (_globalBest.Fitness <= before + 1e-12 && alnsBudget.Remaining.TotalSeconds < 0.5) break;
                }
                while (!alnsBudget.IsExpired);
            }

            RecombineWithSetPartitioning(population, elite, budget);
            FinalExactImprovement(population, elite, budget);
        }

        Solution solution = islandWorker
            ? SolutionBuilder.FromSplit(_ctx.Instance, _ctx.ShortestPaths, _ctx.Catalog, _globalBest.Split)
            : BuildAndValidate(_globalBest);
        ScoreBreakdown score = Evaluator.Evaluate(solution);
        _logger.Log(LogLevel.Info,
            $"memetic done: gens={generation} evals={_evaluations} best={score.Score:F6}");
        return new MemeticResult(_globalBest, solution, score, generation, _evaluations, elite.Members);
    }

    private Individual Eval(GiantTour tour)
    {
        _evaluations++;
        return _evaluator.Evaluate(tour);
    }

    /// <summary>Runs ALNS on the incumbent best and admits the refined solution.</summary>
    private void RefineWithAlns(Population population, ElitePool elite, TimeBudget budget, int iterations)
    {
        LocalSolution ls = LocalSolution.FromSplit(_ctx, _geo, _globalBest.Split);
        LocalSolution refined = _alns.Optimize(ls, budget, iterations);
        _evaluations++;
        Admit(population, elite, IndividualFrom(refined));
    }

    private static Individual IndividualFrom(LocalSolution ls) =>
        new(ls.ToGiantTour(), ls.ToSplitResult(), ls.Score(), directFeasible: true);

    /// <summary>Harvests routes from the elite pool and the incumbent into a route pool, solves the
    /// set-partitioning recombination, and admits the result if it beats the incumbent.</summary>
    private void RecombineWithSetPartitioning(Population population, ElitePool elite, TimeBudget budget)
    {
        if (budget.IsExpired) return;

        var pool = new RoutePool(_ctx.Instance, _cfg.RoutePoolLimit);
        foreach (Individual ind in elite.Members) pool.AddSolution(ind.Split);
        pool.AddSolution(_globalBest.Split); // guarantees the incumbent is representable
        if (pool.Count == 0) return;

        SplitResult? recombined = new SetPartitioningSolver(_ctx.Instance).Solve(pool, budget);
        if (recombined is null) return;

        Individual candidate = IndividualFromSplit(recombined);
        if (candidate.Fitness > _globalBest.Fitness + 1e-9)
        {
            _logger.Log(LogLevel.Debug,
                $"set-partitioning improved best {_globalBest.Fitness:F6} -> {candidate.Fitness:F6}");
            Admit(population, elite, candidate);
        }
    }

    /// <summary>Exact (Held–Karp) per-route reordering of the incumbent, with VND exploiting the
    /// freed time slack; admits the result if it improves the objective.</summary>
    private void FinalExactImprovement(Population population, ElitePool elite, TimeBudget budget)
    {
        if (budget.IsExpired) return;

        LocalSolution ls = LocalSolution.FromSplit(_ctx, _geo, _globalBest.Split);
        _exact.Improve(ls, budget);
        Individual candidate = IndividualFrom(ls);
        if (candidate.Fitness > _globalBest.Fitness + 1e-9)
        {
            _logger.Log(LogLevel.Debug,
                $"exact improvement {_globalBest.Fitness:F6} -> {candidate.Fitness:F6}");
            Admit(population, elite, candidate);
        }
    }

    /// <summary>Builds the final solution and guarantees validity: if the incumbent somehow fails
    /// validation, falls back to a route-first construction (always feasible).</summary>
    private Solution BuildAndValidate(Individual best)
    {
        Solution solution = SolutionBuilder.FromSplit(_ctx.Instance, _ctx.ShortestPaths, _ctx.Catalog, best.Split);
        var report = new Validator(_ctx.Instance, _ctx.Graph).Validate(solution);
        if (report.IsValid) return solution;

        _logger.Log(LogLevel.Warn,
            $"final solution invalid ({report.Errors.Count} error(s)); falling back to route-first construction");
        SplitResult fallback = new RouteFirstConstructor(_ctx).Construct(includeOptionals: true);
        return SolutionBuilder.FromSplit(_ctx.Instance, _ctx.ShortestPaths, _ctx.Catalog, fallback);
    }

    private Individual IndividualFromSplit(SplitResult split)
    {
        var tasks = new List<OrientedTask>();
        foreach (SplitRoute r in split.Routes) tasks.AddRange(r.Tasks);
        var present = new HashSet<int>(tasks.Select(t => t.StreetId));
        foreach (OrientedTask t in _ctx.Catalog.OptionalTasks)
            if (!present.Contains(t.StreetId)) tasks.Add(t);
        foreach (OrientedTask t in _ctx.Catalog.MandatoryTasks)
            if (!present.Contains(t.StreetId)) tasks.Add(t);
        _evaluations++;
        return new Individual(new GiantTour(tasks), split, _evaluator.ScoreOf(split), directFeasible: true);
    }

    private void Admit(Population population, ElitePool elite, Individual ind)
    {
        population.Add(ind);
        elite.Add(ind);
        if (_globalBest is null || ind.Fitness > _globalBest.Fitness)
            _globalBest = ind;
    }

    private GiantTour RouteFirstSeedTour()
    {
        var rf = new RouteFirstConstructor(_ctx).Construct(includeOptionals: true);
        var tasks = new List<OrientedTask>();
        foreach (SplitRoute r in rf.Routes) tasks.AddRange(r.Tasks);
        // Append any optionals not served by route-first so the genotype keeps the full set.
        var present = new HashSet<int>(tasks.Select(t => t.StreetId));
        foreach (var t in _ctx.Catalog.OptionalTasks)
            if (!present.Contains(t.StreetId)) tasks.Add(t);
        foreach (var t in _ctx.Catalog.MandatoryTasks)
            if (!present.Contains(t.StreetId)) tasks.Add(t);
        return new GiantTour(tasks);
    }

    /// <summary>Restart: keep the elite anchors, refill with perturbed/regenerated individuals.</summary>
    private void Diversify(Population population, ElitePool elite, TimeBudget budget)
    {
        int keep = Math.Min(_cfg.EliteCount, elite.Members.Count);
        var survivors = new List<Individual>(elite.Members.Take(keep));

        var fresh = new List<Individual>(survivors);
        // Perturb elite anchors heavily for new starting points.
        while (fresh.Count < _cfg.PopulationSize && !budget.IsExpired)
        {
            Individual baseInd = survivors[_rng.Next(survivors.Count)];
            GiantTour tour = baseInd.Tour.Clone();
            int kicks = 3 + _rng.Next(Math.Max(1, tour.Count / 4));
            for (int i = 0; i < kicks; i++) tour = Operators.Mutate(tour, _ctx.Catalog, _rng);
            Individual ind = _education.Improve(Eval(tour), budget);
            fresh.Add(ind);
            elite.Add(ind);
            if (ind.Fitness > _globalBest.Fitness) _globalBest = ind;
        }

        population.Replace(fresh);
    }

    /// <summary>Construction strategies ordered for the island's search bias.</summary>
    private static ConstructionStrategy[] ProfileStrategies(IslandProfile profile) => profile switch
    {
        IslandProfile.CoverageFirst =>
        [
            ConstructionStrategy.CoverageFirst,
            ConstructionStrategy.DifficultMandatoryFirst,
            ConstructionStrategy.FarthestInsertion,
            ConstructionStrategy.RuralPostman,
            ConstructionStrategy.NearestTask,
            ConstructionStrategy.RandomizedGreedy,
            ConstructionStrategy.RegretInsertion,
            ConstructionStrategy.SavingsBased,
            ConstructionStrategy.EfficiencyFirst,
            ConstructionStrategy.VehicleScarcityFirst,
            ConstructionStrategy.ClusterFirst,
        ],
        IslandProfile.EfficiencyFirst =>
        [
            ConstructionStrategy.EfficiencyFirst,
            ConstructionStrategy.VehicleScarcityFirst,
            ConstructionStrategy.SavingsBased,
            ConstructionStrategy.RuralPostman,
            ConstructionStrategy.NearestTask,
            ConstructionStrategy.CoverageFirst,
            ConstructionStrategy.RandomizedGreedy,
            ConstructionStrategy.RegretInsertion,
            ConstructionStrategy.FarthestInsertion,
            ConstructionStrategy.DifficultMandatoryFirst,
            ConstructionStrategy.ClusterFirst,
        ],
        IslandProfile.AggressiveMutation or IslandProfile.AlnsHeavy =>
        [
            ConstructionStrategy.RandomizedGreedy,
            ConstructionStrategy.ClusterFirst,
            ConstructionStrategy.RuralPostman,
            ConstructionStrategy.NearestTask,
            ConstructionStrategy.CoverageFirst,
            ConstructionStrategy.EfficiencyFirst,
            ConstructionStrategy.RegretInsertion,
            ConstructionStrategy.FarthestInsertion,
            ConstructionStrategy.SavingsBased,
            ConstructionStrategy.DifficultMandatoryFirst,
            ConstructionStrategy.VehicleScarcityFirst,
        ],
        _ => Enum.GetValues<ConstructionStrategy>(),
    };
}
