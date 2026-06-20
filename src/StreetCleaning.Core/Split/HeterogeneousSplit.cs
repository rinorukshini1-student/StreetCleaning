using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Split;

/// <summary>
/// Modified Heterogeneous Split. Given an ordered Giant Tour it partitions the task sequence
/// into contiguous routes, each assigned a vehicle type drawn from the limited fleet, so that
/// every route is time- and capacity-feasible and the total objective value is maximized.
///
/// It is modeled as a resource-constrained shortest path on the split DAG (positions 0..n).
/// An arc i→(j+1) typed <c>t</c> represents "serve tasks[i..j] with one vehicle of type t".
/// Optional tasks additionally admit a zero-cost "skip" arc i→(i+1), so a single DP pass also
/// chooses the optimal served subset of optionals for the given order (mandatory tasks have no
/// skip arc and must be covered). Labels carry the (small, medium, large) counts consumed;
/// Pareto dominance over those counts keeps the state space small, generalizing the explicit
/// <c>DP[pos][small][medium][large]</c> recurrence to fleets of up to 100 vehicles.
/// </summary>
public sealed class HeterogeneousSplit
{
    private readonly Instance _instance;
    private readonly IShortestPathService _sp;
    private readonly TaskCatalog _catalog;
    private readonly int _maxWidth;
    private readonly int _maxLabelsPerNode;

    public HeterogeneousSplit(Instance instance, IShortestPathService sp, TaskCatalog catalog,
        int maxWidth = int.MaxValue, int maxLabelsPerNode = 4096)
    {
        _instance = instance;
        _sp = sp;
        _catalog = catalog;
        _maxWidth = maxWidth;
        _maxLabelsPerNode = maxLabelsPerNode;
    }

    private struct Label
    {
        public double Value;
        public short S, M, L;
        public int PrevPos;
        public int PrevSlot;
        public int SegStart;
        public VehicleType Type;
        public bool Skip;
    }

    public SplitResult Run(GiantTour tour)
    {
        var tasks = tour.Tasks;
        int n = tasks.Count;
        if (n == 0)
            return new SplitResult(Array.Empty<SplitRoute>(), true, 0.0, 0, 0);

        var eval = new SegmentEvaluator(_instance, _sp, tasks, _catalog);
        int availS = _instance.SmallCount, availM = _instance.MediumCount, availL = _instance.LargeCount;

        var optional = new bool[n];
        for (int p = 0; p < n; p++)
            optional[p] = _instance.Streets[tasks[p].StreetId].Category == StreetCategory.Optional;

        var dp = new List<Label>[n + 1];
        for (int p = 0; p <= n; p++) dp[p] = new List<Label>();
        dp[0].Add(new Label { Value = 0, S = 0, M = 0, L = 0, PrevPos = -1, PrevSlot = -1, SegStart = -1 });

        for (int i = 0; i < n; i++)
        {
            var source = dp[i];
            if (source.Count == 0) continue;

            // Zero-cost skip arc: an optional task may be left uncleaned.
            if (optional[i])
            {
                for (int slot = 0; slot < source.Count; slot++)
                {
                    Label cur = source[slot];
                    Relax(dp[i + 1], new Label
                    {
                        Value = cur.Value,
                        S = cur.S, M = cur.M, L = cur.L,
                        PrevPos = i, PrevSlot = slot, SegStart = -1, Skip = true,
                    });
                }
            }

            // Enumerate segments [i..j]; openTime (without the return arc) grows monotonically,
            // giving a sound early-termination bound.
            long widthLimit = (long)i + _maxWidth - 1;
            int jMax = widthLimit >= n - 1 ? n - 1 : (int)widthLimit;
            for (int j = i; j <= jMax; j++)
            {
                if (!eval.Connected(i, j)) break; // an unreachable internal link blocks all longer segments
                if (eval.OpenTime(i, j) > _instance.TimeLimit) break;

                long time = eval.SegmentTime(i, j);
                if (time > _instance.TimeLimit) continue; // return arc pushed it over; a later j may still fit

                int maxReq = eval.SegmentMaxRequirement(i, j);
                for (int slot = 0; slot < source.Count; slot++)
                {
                    Label cur = source[slot];
                    TryType(dp, eval, i, j, slot, cur, VehicleType.Small, maxReq, availS, availM, availL);
                    TryType(dp, eval, i, j, slot, cur, VehicleType.Medium, maxReq, availS, availM, availL);
                    TryType(dp, eval, i, j, slot, cur, VehicleType.Large, maxReq, availS, availM, availL);
                }
            }
        }

        return Reconstruct(dp, eval, tasks, n);
    }

    private void TryType(List<Label>[] dp, SegmentEvaluator eval, int i, int j, int slot, in Label cur,
        VehicleType type, int maxReq, int availS, int availM, int availL)
    {
        if (!type.CanClean(maxReq)) return;

        int ns = cur.S, nm = cur.M, nl = cur.L;
        switch (type)
        {
            case VehicleType.Small: if (ns + 1 > availS) return; ns++; break;
            case VehicleType.Medium: if (nm + 1 > availM) return; nm++; break;
            case VehicleType.Large: if (nl + 1 > availL) return; nl++; break;
        }

        var label = new Label
        {
            Value = cur.Value + eval.SegmentValue(i, j, type),
            S = (short)ns,
            M = (short)nm,
            L = (short)nl,
            PrevPos = i,
            PrevSlot = slot,
            SegStart = i,
            Type = type,
        };
        Relax(dp[j + 1], label);
    }

    /// <summary>Inserts a label, enforcing Pareto dominance over (S,M,L) counts vs. value.</summary>
    private void Relax(List<Label> list, in Label candidate)
    {
        for (int k = 0; k < list.Count; k++)
        {
            Label e = list[k];
            if (e.S <= candidate.S && e.M <= candidate.M && e.L <= candidate.L && e.Value >= candidate.Value)
                return; // dominated by an existing label
        }

        // Remove labels dominated by the candidate.
        short cs = candidate.S, cm = candidate.M, cl = candidate.L;
        double cv = candidate.Value;
        list.RemoveAll(e => cs <= e.S && cm <= e.M && cl <= e.L && cv >= e.Value);
        list.Add(candidate);

        if (list.Count > _maxLabelsPerNode)
        {
            list.Sort(static (a, b) => b.Value.CompareTo(a.Value));
            list.RemoveRange(_maxLabelsPerNode, list.Count - _maxLabelsPerNode);
        }
    }

    private SplitResult Reconstruct(List<Label>[] dp, SegmentEvaluator eval,
        List<OrientedTask> tasks, int n)
    {
        var finals = dp[n];
        if (finals.Count == 0)
            return SplitResult.Infeasible(n);

        int bestSlot = 0;
        for (int k = 1; k < finals.Count; k++)
            if (finals[k].Value > finals[bestSlot].Value) bestSlot = k;

        var routes = new List<SplitRoute>();
        int pos = n, slot = bestSlot;
        double totalValue = finals[bestSlot].Value;
        int served = 0;
        while (pos > 0)
        {
            Label lbl = dp[pos][slot];
            if (lbl.Skip)
            {
                pos = lbl.PrevPos; // task pos-1 was an optional left uncleaned
                slot = lbl.PrevSlot;
                continue;
            }

            int i = lbl.SegStart;
            int j = pos - 1;
            var segTasks = new List<OrientedTask>(j - i + 1);
            for (int k = i; k <= j; k++) segTasks.Add(tasks[k]);
            served += segTasks.Count;

            routes.Add(new SplitRoute(
                lbl.Type, segTasks,
                eval.SegmentTime(i, j),
                eval.SegmentLength(i, j),
                eval.SegmentWaste(i, j, lbl.Type)));

            pos = lbl.PrevPos;
            slot = lbl.PrevSlot;
        }

        routes.Reverse();
        return new SplitResult(routes, feasible: true, totalValue, served, totalTaskCount: n);
    }
}
