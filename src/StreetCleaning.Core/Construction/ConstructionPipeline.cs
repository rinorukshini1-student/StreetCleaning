using StreetCleaning.Core.Model;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Construction;

/// <summary>The end-to-end outcome of turning a Giant Tour into a concrete, scored solution.</summary>
public sealed class ConstructionResult
{
    public ConstructionResult(GiantTour tour, SplitResult split, Solution solution, ScoreBreakdown score)
    {
        Tour = tour;
        Split = split;
        Solution = solution;
        Score = score;
    }

    public GiantTour Tour { get; }

    public SplitResult Split { get; }

    public Solution Solution { get; }

    public ScoreBreakdown Score { get; }

    public bool Feasible => Split.Feasible;
}

/// <summary>
/// Drives Giant Tour → Modified Heterogeneous Split → Solution. If the full tour cannot be
/// split within the fleet/time budget, optional streets are progressively deactivated (lowest
/// coverage benefit first) and the split retried, guaranteeing a feasible solution whenever the
/// mandatory-only sub-instance is feasible.
/// </summary>
public sealed class ConstructionPipeline
{
    private readonly SolverContext _ctx;
    private readonly HeterogeneousSplit _splitter;
    private readonly TaskSequencer _sequencer;
    private readonly RouteFirstConstructor _routeFirst;

    public ConstructionPipeline(SolverContext ctx, int maxSegmentWidth = int.MaxValue)
    {
        _ctx = ctx;
        _splitter = new HeterogeneousSplit(ctx.Instance, ctx.ShortestPaths, ctx.Catalog, maxSegmentWidth);
        _sequencer = new TaskSequencer(ctx.Instance, ctx.Catalog, ctx.ShortestPaths);
        _routeFirst = new RouteFirstConstructor(ctx);
    }

    public ConstructionResult Run(GiantTour tour)
    {
        SplitResult split = _splitter.Run(tour);
        GiantTour effective = tour;

        if (!split.Feasible)
            (effective, split) = MakeFeasible(tour);

        // Final guarantee: when the contiguous Split cannot represent a feasible plan (scarce
        // vehicles serving scattered streets), fall back to route-first parallel insertion.
        if (!split.Feasible)
        {
            SplitResult rf = _routeFirst.Construct(includeOptionals: true);
            if (rf.Feasible)
            {
                split = rf;
                effective = GiantTourFromRoutes(rf);
            }
        }

        Solution solution = split.Feasible
            ? SolutionBuilder.FromSplit(_ctx.Instance, _ctx.ShortestPaths, _ctx.Catalog, split)
            : Solution.Idle(_ctx.Instance);

        ScoreBreakdown score = Evaluator.Evaluate(solution);
        return new ConstructionResult(effective, split, solution, score);
    }

    /// <summary>Encodes the route-first plan as a Giant Tour (routes concatenated in order).</summary>
    private static GiantTour GiantTourFromRoutes(SplitResult split)
    {
        var tasks = new List<OrientedTask>();
        foreach (SplitRoute r in split.Routes)
            tasks.AddRange(r.Tasks);
        return new GiantTour(tasks);
    }

    /// <summary>
    /// Repair by re-ordering. The Split now skips optionals on its own, so feasibility only
    /// concerns the mandatory streets. Because each vehicle serves one contiguous segment, tasks
    /// needing a scarce vehicle type must be grouped contiguously; capacity grouping (heavy /
    /// medium / light blocks, each nearest-neighbour sequenced) provides that. The route-first
    /// fallback in <see cref="Run"/> handles any residual infeasibility.
    /// </summary>
    private (GiantTour tour, SplitResult split) MakeFeasible(GiantTour tour)
    {
        var grouped = _sequencer.GroupByCapacity(tour.Tasks);
        var split = _splitter.Run(grouped);
        return (grouped, split);
    }
}
