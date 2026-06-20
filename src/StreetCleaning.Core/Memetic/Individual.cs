using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Memetic;

/// <summary>
/// A memetic individual: a Giant Tour genotype together with its evaluated Split, official
/// score, and diversity bookkeeping. The fitness is the official objective; a "direct feasible"
/// flag records whether the individual's own task order produced a feasible Split (so order
/// mattered) versus falling back to the order-independent route-first baseline.
/// </summary>
public sealed class Individual
{
    public Individual(GiantTour tour, SplitResult split, ScoreBreakdown score, bool directFeasible)
    {
        Tour = tour;
        Split = split;
        Score = score;
        DirectFeasible = directFeasible;
    }

    public GiantTour Tour { get; }

    public SplitResult Split { get; }

    public ScoreBreakdown Score { get; }

    public bool DirectFeasible { get; }

    /// <summary>Official objective value (higher is better).</summary>
    public double Fitness => Score.Score;

    /// <summary>Rank-blended fitness + diversity score, assigned by the population.</summary>
    public double BiasedFitness { get; set; }

    private int[]? _successor;

    /// <summary>
    /// Successor signature: <c>Successor[streetId]</c> = the street id that follows it in the
    /// tour (-1 for the last). Used for the broken-pairs diversity distance. Indexed by street id.
    /// </summary>
    public int[] Successor(int streetCount)
    {
        if (_successor is not null) return _successor;
        var succ = new int[streetCount];
        Array.Fill(succ, -1);
        var tasks = Tour.Tasks;
        for (int i = 0; i < tasks.Count; i++)
            succ[tasks[i].StreetId] = i + 1 < tasks.Count ? tasks[i + 1].StreetId : -1;
        _successor = succ;
        return succ;
    }
}
