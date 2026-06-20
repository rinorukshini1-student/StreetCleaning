using StreetCleaning.Core.Construction;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Memetic;

/// <summary>
/// Evaluates Giant Tours into <see cref="Individual"/>s. A tour is split directly (its order is
/// honored); if its own order admits no feasible Split — e.g. scarce vehicles for scattered
/// streets — it falls back to a cached, order-independent route-first baseline so the individual
/// still has a feasible, scored solution. Thread-safe for concurrent evaluation.
/// </summary>
public sealed class TourEvaluator
{
    private readonly SolverContext _ctx;
    private readonly HeterogeneousSplit _splitter;
    private readonly RouteFirstConstructor _routeFirst;

    private readonly object _baselineLock = new();
    private SplitResult? _baselineSplit;
    private ScoreBreakdown _baselineScore;

    public TourEvaluator(SolverContext ctx, int maxSegmentWidth = int.MaxValue)
    {
        _ctx = ctx;
        _splitter = new HeterogeneousSplit(ctx.Instance, ctx.ShortestPaths, ctx.Catalog, maxSegmentWidth);
        _routeFirst = new RouteFirstConstructor(ctx);
    }

    public Individual Evaluate(GiantTour tour)
    {
        SplitResult split = _splitter.Run(tour);
        if (split.Feasible)
            return new Individual(tour, split, ScoreOf(split), directFeasible: true);

        var (baseSplit, baseScore) = Baseline();
        return new Individual(tour, baseSplit, baseScore, directFeasible: false);
    }

    /// <summary>Official score of a split from its served totals.</summary>
    public ScoreBreakdown ScoreOf(SplitResult split)
    {
        double cleanedLength = 0, waste = 0;
        int count = 0;
        foreach (SplitRoute r in split.Routes)
        {
            cleanedLength += r.Length;
            waste += r.Waste;
            count += r.CleanedCount;
        }
        return Evaluator.FromTotals(_ctx.Instance, cleanedLength, waste, count);
    }

    private (SplitResult, ScoreBreakdown) Baseline()
    {
        if (_baselineSplit is not null) return (_baselineSplit, _baselineScore);
        lock (_baselineLock)
        {
            if (_baselineSplit is null)
            {
                SplitResult rf = _routeFirst.Construct(includeOptionals: true);
                _baselineScore = ScoreOf(rf);
                _baselineSplit = rf;
            }
        }
        return (_baselineSplit, _baselineScore);
    }
}
