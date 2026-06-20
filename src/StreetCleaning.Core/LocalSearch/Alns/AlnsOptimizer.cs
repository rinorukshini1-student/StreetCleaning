using StreetCleaning.Core.Infrastructure;

namespace StreetCleaning.Core.LocalSearch.Alns;

/// <summary>
/// Adaptive Large Neighborhood Search. Each iteration ruins the current solution with one of
/// several destroy operators and recreates it with a repair operator, intensifies the result with
/// <see cref="VndOptimizer">VND</see>, and accepts it under a simulated-annealing criterion.
/// Operators are chosen by a roulette wheel whose weights adapt to recent performance
/// (Ropke &amp; Pisinger reward tiers). Only mandatory-feasible candidates compete; the best
/// solution found is returned. The whole run is bounded by the shared <see cref="TimeBudget"/>.
/// </summary>
public sealed class AlnsOptimizer
{
    // Ropke & Pisinger reward tiers.
    private const double RewardNewBest = 33;
    private const double RewardBetter = 9;
    private const double RewardAccepted = 13;
    private const double MinWeight = 0.05;

    /// <summary>Objective gap below the best within which a candidate is worth a full VND polish.</summary>
    private const double IntensifyMargin = 0.01;

    private readonly SolverContext _ctx;
    private readonly SolverConfig _cfg;
    private readonly Rng _rng;
    private readonly VndOptimizer _vnd;

    private readonly IDestroyOperator[] _destroy;
    private readonly IRepairOperator[] _repair;
    private readonly double[] _wd;
    private readonly double[] _wr;

    public AlnsOptimizer(SolverContext ctx, SolverConfig cfg, Rng rng, VndOptimizer vnd)
    {
        _ctx = ctx;
        _cfg = cfg;
        _rng = rng;
        _vnd = vnd;

        _destroy = new IDestroyOperator[]
        {
            new RandomRemoval(),
            new WorstRemoval(),
            new RelatedRemoval(),
            new RouteRemoval(),
        };
        _repair = new IRepairOperator[]
        {
            new RegretRepair(1, "greedy"),
            new RegretRepair(2, "regret2"),
            new RegretRepair(3, "regret3"),
        };

        _wd = new double[_destroy.Length];
        _wr = new double[_repair.Length];
        Array.Fill(_wd, 1.0);
        Array.Fill(_wr, 1.0);
    }

    /// <summary>Refines <paramref name="seed"/> in place (VND first), returning the best solution
    /// discovered as a fresh clone. The seed is assumed mandatory-feasible.</summary>
    public LocalSolution Optimize(LocalSolution seed, TimeBudget budget, int iterations)
    {
        _vnd.Optimize(seed, budget);

        LocalSolution current = seed;
        double curObj = current.Objective();
        LocalSolution best = current.Clone();
        double bestObj = curObj;

        int universe = _ctx.Catalog.CleanableCount;
        int minRem = Math.Max(1, (int)(universe * _cfg.AlnsDestroyMinFraction));
        int maxRem = Math.Max(minRem, (int)(universe * _cfg.AlnsDestroyMaxFraction));

        double t0 = Math.Max(1e-9, _cfg.AlnsStartTemperature);
        double tEnd = Math.Max(1e-12, _cfg.AlnsEndTemperature);
        double cooling = iterations > 1 ? Math.Pow(tEnd / t0, 1.0 / iterations) : 1.0;
        double temp = t0;

        var sd = new double[_destroy.Length];
        var nd = new int[_destroy.Length];
        var sr = new double[_repair.Length];
        var nr = new int[_repair.Length];
        int segment = Math.Max(1, _cfg.AlnsSegmentLength);

        for (int it = 0; it < iterations; it++)
        {
            if ((it & 15) == 0 && budget.IsExpired) break;

            int di = _rng.WeightedPick(_wd);
            int ri = _rng.WeightedPick(_wr);
            nd[di]++;
            nr[ri]++;

            LocalSolution candidate = current.Clone();
            int count = _rng.Next(minRem, maxRem + 1);
            var removed = new List<int>(count);
            _destroy[di].Destroy(candidate, count, _rng, removed);
            _repair[ri].Repair(candidate, removed, _rng);

            double reward = 0;
            if (candidate.AllMandatoryServed())
            {
                double candObj = candidate.Objective();
                // Intensify only promising candidates with the (costly) VND, so most iterations
                // stay cheap and the search explores many ruin/recreate neighborhoods.
                if (candObj > bestObj - IntensifyMargin)
                {
                    _vnd.Optimize(candidate, budget);
                    candObj = candidate.Objective();
                }
                if (candObj > bestObj + 1e-9)
                {
                    best = candidate.Clone();
                    bestObj = candObj;
                    current = candidate;
                    curObj = candObj;
                    reward = RewardNewBest;
                }
                else if (candObj > curObj + 1e-9)
                {
                    current = candidate;
                    curObj = candObj;
                    reward = RewardBetter;
                }
                else if (Accept(candObj, curObj, temp))
                {
                    current = candidate;
                    curObj = candObj;
                    reward = RewardAccepted;
                }
            }

            sd[di] += reward;
            sr[ri] += reward;
            temp *= cooling;

            if ((it + 1) % segment == 0)
            {
                UpdateWeights(_wd, sd, nd);
                UpdateWeights(_wr, sr, nr);
            }
        }

        return best;
    }

    private bool Accept(double candObj, double curObj, double temp)
    {
        if (candObj >= curObj) return true;
        if (temp <= 1e-12) return false;
        double prob = Math.Exp((candObj - curObj) / temp);
        return _rng.NextDouble() < prob;
    }

    private void UpdateWeights(double[] weights, double[] scores, int[] uses)
    {
        double reaction = _cfg.AlnsWeightReaction;
        for (int i = 0; i < weights.Length; i++)
        {
            if (uses[i] > 0)
            {
                double avg = scores[i] / uses[i];
                weights[i] = Math.Max(MinWeight, (1 - reaction) * weights[i] + reaction * avg);
            }
            scores[i] = 0;
            uses[i] = 0;
        }
    }
}
