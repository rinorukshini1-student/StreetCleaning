using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Exact;

/// <summary>
/// The exact-improvement stage: each small route is reordered to its provably minimum time with
/// <see cref="ExactRouteOptimizer">Held–Karp</see>, then VND converts the freed slack into served
/// optionals and waste-reducing reassignments. The two steps alternate until neither changes the
/// solution. Time-only reordering never changes the objective directly, so the stage can only
/// maintain or improve the score, and it always preserves feasibility.
/// </summary>
public sealed class ExactImprovement
{
    private readonly ExactRouteOptimizer _opt;
    private readonly VndOptimizer _vnd;

    public ExactImprovement(RouteGeometry geo, VndOptimizer vnd, int maxTasks)
    {
        _opt = new ExactRouteOptimizer(geo, maxTasks);
        _vnd = vnd;
    }

    public bool Improve(LocalSolution sol, TimeBudget budget, int maxRounds = 8)
    {
        bool any = false;
        for (int round = 0; round < maxRounds; round++)
        {
            if (budget.IsExpired) break;

            bool changed = false;
            foreach (RouteState route in sol.Routes)
            {
                int n = route.Tasks.Count;
                if (n < 2 || n > _opt.MaxTasks) continue;
                if (budget.IsExpired) break;

                var res = _opt.Optimize(route.Tasks);
                if (res is { } r && r.time < route.Time)
                {
                    route.Tasks.Clear();
                    route.Tasks.AddRange(r.order);
                    route.Recompute(sol.Geometry);
                    changed = true;
                }
            }

            if (changed) sol.RecomputeAggregates();
            bool improved = _vnd.Optimize(sol, budget);
            any |= changed || improved;
            if (!changed && !improved) break;
        }
        return any;
    }
}
