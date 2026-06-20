using StreetCleaning.Core.Infrastructure;

namespace StreetCleaning.Core.LocalSearch.Alns;

/// <summary>A "recreate" operator: reinserts the removed streets. Mandatory streets are always
/// placed (a candidate that cannot place them all is left infeasible and rejected by the search);
/// optional streets are inserted only while they improve the objective.</summary>
public interface IRepairOperator
{
    string Name { get; }
    void Repair(LocalSolution sol, List<int> removed, Rng rng);
}

/// <summary>
/// Regret-k insertion. Each step inserts the street with the greatest "regret" — the gap between
/// its best insertion and its next-best alternatives — so streets that would become expensive if
/// deferred are placed first. With k = 1 this degenerates to classic greedy (global cheapest)
/// insertion. Mandatory streets carry a large priority bonus to guarantee feasibility.
/// </summary>
public sealed class RegretRepair : IRepairOperator
{
    private const double Eps = 1e-9;
    private const double MandatoryBonus = 1e6;
    private const double ScarcityUnit = 1e3;

    private readonly int _k;

    public RegretRepair(int k, string name)
    {
        _k = Math.Max(1, k);
        Name = name;
    }

    public string Name { get; }

    public void Repair(LocalSolution sol, List<int> removed, Rng rng)
    {
        var pending = new List<int>(removed);

        while (pending.Count > 0)
        {
            double bestScore = double.NegativeInfinity;
            int chosenIndex = -1;
            InsertionMove chosenMove = InsertionMove.None;

            for (int p = 0; p < pending.Count; p++)
            {
                int sid = pending[p];
                bool mandatory = sol.Catalog.IsMandatory(sid);
                List<InsertionMove> moves = sol.FeasibleInsertions(sid);

                if (moves.Count == 0)
                {
                    if (mandatory)
                    {
                        // No feasible slot for a required street: force selection so the loop ends
                        // and the (infeasible) candidate is rejected upstream.
                        chosenIndex = p;
                        chosenMove = InsertionMove.None;
                        bestScore = double.PositiveInfinity;
                    }
                    continue;
                }

                if (!mandatory && moves[0].DeltaObj <= Eps) continue; // optional not worth serving

                double regret = 0;
                int limit = Math.Min(_k, moves.Count);
                for (int j = 1; j < limit; j++) regret += moves[0].DeltaObj - moves[j].DeltaObj;
                if (moves.Count < _k) regret += (_k - moves.Count) * ScarcityUnit;
                double score = regret + moves[0].DeltaObj + (mandatory ? MandatoryBonus : 0);

                if (score > bestScore)
                {
                    bestScore = score;
                    chosenIndex = p;
                    chosenMove = moves[0];
                }
            }

            if (chosenIndex < 0) break;           // only non-beneficial optionals remain
            int chosenSid = pending[chosenIndex];
            pending.RemoveAt(chosenIndex);
            if (!chosenMove.Found) continue;      // unplaceable mandatory: leave unserved (infeasible)
            sol.ApplyInsertion(chosenSid, chosenMove);
        }
    }
}
