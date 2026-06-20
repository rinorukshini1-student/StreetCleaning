using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Memetic;

/// <summary>
/// "Education": the local-improvement half of the memetic algorithm. Each individual is driven to
/// a local optimum by route-level <see cref="VndOptimizer">Variable Neighborhood Descent</see>,
/// then perturbed with a few order/orientation kicks and re-descended (an iterated-local-search
/// loop) to escape shallow optima. Bounded by a move budget and the global time budget.
/// </summary>
public sealed class Education
{
    private readonly SolverContext _ctx;
    private readonly TourEvaluator _evaluator;
    private readonly Rng _rng;
    private readonly double _intensity;
    private readonly RouteGeometry _geo;
    private readonly VndOptimizer _vnd;

    public Education(SolverContext ctx, TourEvaluator evaluator, Rng rng, double intensity, int vndMaxIterations)
    {
        _ctx = ctx;
        _evaluator = evaluator;
        _rng = rng;
        _intensity = intensity;
        _geo = new RouteGeometry(ctx.Instance, ctx.ShortestPaths, ctx.Catalog);
        _vnd = new VndOptimizer(ctx.CandidateLists, vndMaxIterations);
    }

    public Individual Improve(Individual start, TimeBudget budget)
    {
        Individual best = Descend(start, budget);

        int rounds = (int)Math.Clamp(_intensity, 1, 8);
        int sinceImprovement = 0;
        int patience = Math.Max(2, rounds);

        for (int round = 0; round < rounds * 4; round++)
        {
            if (budget.IsExpired) break;

            GiantTour kicked = best.Tour.Clone();
            int kicks = 1 + _rng.Next(3);
            for (int k = 0; k < kicks; k++)
                kicked = Operators.Mutate(kicked, _ctx.Catalog, _rng);

            Individual candidate = Descend(_evaluator.Evaluate(kicked), budget);
            if (candidate.Fitness > best.Fitness + 1e-9)
            {
                best = candidate;
                sinceImprovement = 0;
            }
            else if (++sinceImprovement >= patience)
            {
                break;
            }
        }

        return best;
    }

    /// <summary>Runs VND on the individual's routes and returns the resulting local optimum.</summary>
    private Individual Descend(Individual ind, TimeBudget budget)
    {
        LocalSolution ls = LocalSolution.FromSplit(_ctx, _geo, ind.Split);
        _vnd.Optimize(ls, budget);

        SplitResult split = ls.ToSplitResult();
        GiantTour tour = ls.ToGiantTour();
        ScoreBreakdown score = ls.Score();
        return new Individual(tour, split, score, directFeasible: true);
    }
}
