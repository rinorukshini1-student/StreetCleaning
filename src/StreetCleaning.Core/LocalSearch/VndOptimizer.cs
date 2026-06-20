using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.LocalSearch;

/// <summary>
/// Variable Neighborhood Descent over the explicit vehicle routes. Neighborhoods are scanned in a
/// fixed order; the first improving move is applied and the search restarts from the first
/// neighborhood. "Improving" is lexicographic on (objective ↑, total route time ↓): waste-reducing
/// relocations/swaps and profitable optional insertions raise the objective, while time-reducing
/// (intra Or-opt, orientation, equal-cost relocations) moves create the slack that later lets more
/// optionals be inserted. Every move provably keeps each route within the time limit, so the
/// solution stays feasible, and the lexicographic value strictly increases so the descent
/// terminates.
/// </summary>
public sealed class VndOptimizer
{
    private const double Eps = 1e-9;

    private readonly int[] _segLengths = { 1, 2, 3 };
    private readonly TaskCandidateLists? _candidates;
    private readonly int _maxIterations;

    public VndOptimizer(TaskCandidateLists? candidates = null, int maxIterations = 100_000)
    {
        _candidates = candidates;
        _maxIterations = Math.Max(1, maxIterations);
    }

    public bool Optimize(LocalSolution sol, TimeBudget budget, int maxIterations = -1)
    {
        int cap = maxIterations > 0 ? maxIterations : _maxIterations;
        bool anyImprovement = false;
        int iterations = 0;

        bool improved = true;
        while (improved && iterations < cap)
        {
            if ((iterations & 15) == 0 && budget.IsExpired) break;
            iterations++;

            improved =
                InsertOptional(sol) ||
                RemoveOptional(sol) ||
                RelocateInter(sol) ||
                SwapInter(sol) ||
                IntraReinsert(sol) ||
                OrientationFlip(sol);

            anyImprovement |= improved;
        }

        return anyImprovement;
    }

    private static bool ObjUp(double dObj) => dObj > Eps;

    private static bool Lateral(double dObj, long dTime) => dObj > -Eps && dTime < 0;

    // ---- N1: insert an unserved optional where it raises the objective --------------------
    private bool InsertOptional(LocalSolution sol)
    {
        RouteGeometry geo = sol.Geometry;
        TaskCatalog cat = sol.Catalog;
        double normLen = sol.LMax > 0 ? sol.Alpha / sol.LMax : 0;
        double normWaste = sol.WMax > 0 ? (1 - sol.Alpha) / sol.WMax : 0;

        foreach (int sid in sol.UnservedOptionals)
        {
            int req = cat.Requirement(cat.DefaultTask(sid));
            double km = cat.LengthKm(cat.DefaultTask(sid));
            double len = cat.Length(cat.DefaultTask(sid));
            bool canRev = cat.CanReverse(sid);

            foreach (RouteState r in sol.Routes)
            {
                if (_candidates is not null && !_candidates.RouteIsCandidate(sid, r)) continue;
                if (!r.Type.CanClean(req)) continue;
                double dWaste = (r.Capacity - req) * km;
                double dObj = len * normLen - dWaste * normWaste;
                if (!ObjUp(dObj)) continue; // gain independent of position; skip whole route if non-positive

                for (int pos = 0; pos <= r.Tasks.Count; pos++)
                {
                    OrientedTask fwd = new(sid, true);
                    long d1 = geo.InsertDelta(r.Tasks, pos, fwd);
                    if (r.Time + d1 <= sol.TimeLimit)
                    {
                        ApplyInsert(sol, r, pos, fwd, sid);
                        return true;
                    }
                    if (canRev)
                    {
                        OrientedTask rev = new(sid, false);
                        long d2 = geo.InsertDelta(r.Tasks, pos, rev);
                        if (r.Time + d2 <= sol.TimeLimit)
                        {
                            ApplyInsert(sol, r, pos, rev, sid);
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }

    // ---- N2: drop a served optional that costs more efficiency than its coverage is worth --
    private bool RemoveOptional(LocalSolution sol)
    {
        TaskCatalog cat = sol.Catalog;
        double normLen = sol.LMax > 0 ? sol.Alpha / sol.LMax : 0;
        double normWaste = sol.WMax > 0 ? (1 - sol.Alpha) / sol.WMax : 0;

        foreach (RouteState r in sol.Routes)
        {
            for (int i = 0; i < r.Tasks.Count; i++)
            {
                int sid = r.Tasks[i].StreetId;
                if (cat.IsMandatory(sid)) continue;
                int req = cat.Requirement(r.Tasks[i]);
                double km = cat.LengthKm(r.Tasks[i]);
                double len = cat.Length(r.Tasks[i]);
                double dObj = -len * normLen + (r.Capacity - req) * km * normWaste;
                if (ObjUp(dObj))
                {
                    ApplyRemove(sol, r, i, sid, optional: true);
                    return true;
                }
            }
        }
        return false;
    }

    // ---- N3: relocate a served task to another route (waste reduction or time compaction) -
    private bool RelocateInter(LocalSolution sol)
    {
        RouteGeometry geo = sol.Geometry;
        TaskCatalog cat = sol.Catalog;
        double normWaste = sol.WMax > 0 ? (1 - sol.Alpha) / sol.WMax : 0;
        var routes = sol.Routes;

        for (int ai = 0; ai < routes.Count; ai++)
        {
            RouteState a = routes[ai];
            for (int i = 0; i < a.Tasks.Count; i++)
            {
                OrientedTask t = a.Tasks[i];
                int req = cat.Requirement(t);
                double km = cat.LengthKm(t);
                long removeDelta = geo.RemoveDelta(a.Tasks, i);
                bool canRev = cat.CanReverse(t.StreetId);

                for (int bi = 0; bi < routes.Count; bi++)
                {
                    if (bi == ai) continue;
                    RouteState b = routes[bi];
                    if (_candidates is not null && !_candidates.RouteIsCandidate(t.StreetId, b)) continue;
                    if (!b.Type.CanClean(req)) continue;
                    double dWaste = (b.Capacity - a.Capacity) * km;
                    double dObj = -dWaste * normWaste;

                    for (int pos = 0; pos <= b.Tasks.Count; pos++)
                    {
                        OrientedTask fwd = t.Forward ? t : new OrientedTask(t.StreetId, true);
                        long insF = geo.InsertDelta(b.Tasks, pos, fwd);
                        if (b.Time + insF <= sol.TimeLimit)
                        {
                            long dTime = removeDelta + insF;
                            if (ObjUp(dObj) || Lateral(dObj, dTime))
                            {
                                ApplyRelocate(sol, a, i, b, pos, fwd);
                                return true;
                            }
                        }
                        if (canRev)
                        {
                            OrientedTask rev = new(t.StreetId, false);
                            long insR = geo.InsertDelta(b.Tasks, pos, rev);
                            if (b.Time + insR <= sol.TimeLimit)
                            {
                                long dTime = removeDelta + insR;
                                if (ObjUp(dObj) || Lateral(dObj, dTime))
                                {
                                    ApplyRelocate(sol, a, i, b, pos, rev);
                                    return true;
                                }
                            }
                        }
                    }
                }
            }
        }
        return false;
    }

    // ---- N4: swap two served tasks between different routes (in place) --------------------
    private bool SwapInter(LocalSolution sol)
    {
        RouteGeometry geo = sol.Geometry;
        TaskCatalog cat = sol.Catalog;
        double normWaste = sol.WMax > 0 ? (1 - sol.Alpha) / sol.WMax : 0;
        var routes = sol.Routes;

        for (int ai = 0; ai < routes.Count; ai++)
        {
            RouteState a = routes[ai];
            for (int i = 0; i < a.Tasks.Count; i++)
            {
                OrientedTask ta = a.Tasks[i];
                int reqa = cat.Requirement(ta);
                double kma = cat.LengthKm(ta);

                for (int bi = ai + 1; bi < routes.Count; bi++)
                {
                    RouteState b = routes[bi];
                    for (int j = 0; j < b.Tasks.Count; j++)
                    {
                        OrientedTask tb = b.Tasks[j];
                        int reqb = cat.Requirement(tb);
                        double kmb = cat.LengthKm(tb);
                        if (!a.Type.CanClean(reqb) || !b.Type.CanClean(reqa)) continue;

                        // Best orientation for tb placed into a at slot i, and ta into b at slot j.
                        (long dA, OrientedTask tbInA) = BestReplace(geo, cat, a.Tasks, i, tb);
                        (long dB, OrientedTask taInB) = BestReplace(geo, cat, b.Tasks, j, ta);
                        if (a.Time + dA > sol.TimeLimit || b.Time + dB > sol.TimeLimit) continue;

                        double dWaste = (b.Capacity - a.Capacity) * (kma - kmb);
                        double dObj = -dWaste * normWaste;
                        long dTime = dA + dB;
                        if (ObjUp(dObj) || Lateral(dObj, dTime))
                        {
                            a.Tasks[i] = tbInA;
                            b.Tasks[j] = taInB;
                            a.Recompute(geo);
                            b.Recompute(geo);
                            sol.RecomputeAggregates();
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }

    // ---- N5: intra-route Or-opt / segment reversal to cut route time (creates slack) ------
    private bool IntraReinsert(LocalSolution sol)
    {
        RouteGeometry geo = sol.Geometry;
        TaskCatalog cat = sol.Catalog;
        foreach (RouteState r in sol.Routes)
        {
            int n = r.Tasks.Count;
            if (n < 2) continue;

            foreach (int segLen in _segLengths)
            {
                if (segLen >= n) break;
                int rest = n - segLen;
                for (int i = 0; i + segLen <= n; i++)
                {
                    for (int insertAt = 0; insertAt <= rest; insertAt++)
                    {
                        if (TryIntraMove(sol, geo, cat, r, i, segLen, insertAt, reverse: false)) return true;
                        if (segLen > 1 && TryIntraMove(sol, geo, cat, r, i, segLen, insertAt, reverse: true)) return true;
                    }
                }
            }
        }
        return false;
    }

    private static bool TryIntraMove(LocalSolution sol, RouteGeometry geo, TaskCatalog cat, RouteState r, int i, int segLen, int insertAt, bool reverse)
    {
        var cand = BuildReinsert(cat, r.Tasks, i, segLen, insertAt, reverse);
        if (cand is null) return false;
        long t = geo.RouteTime(cand);
        if (t < r.Time)
        {
            r.Tasks.Clear();
            r.Tasks.AddRange(cand);
            r.Recompute(geo);
            sol.RecomputeAggregates();
            return true;
        }
        return false;
    }

    /// <summary>Removes the segment [i, i+segLen) (optionally reversed) and reinserts it at the
    /// given index in the remaining list. Returns null for the no-op.</summary>
    private static List<OrientedTask>? BuildReinsert(TaskCatalog cat, List<OrientedTask> tasks, int i, int segLen, int insertAt, bool reverse)
    {
        int n = tasks.Count;
        var seg = new List<OrientedTask>(segLen);
        for (int k = 0; k < segLen; k++) seg.Add(tasks[i + k]);
        if (reverse)
        {
            seg.Reverse();
            // Flip orientation only for two-way streets; one-way tasks keep their legal direction.
            for (int k = 0; k < seg.Count; k++)
                if (cat.CanReverse(seg[k].StreetId)) seg[k] = seg[k].Reversed();
        }

        var rest = new List<OrientedTask>(n - segLen);
        for (int k = 0; k < n; k++)
        {
            if (k >= i && k < i + segLen) continue;
            rest.Add(tasks[k]);
        }

        if (insertAt < 0 || insertAt > rest.Count) return null;
        // The original segment position maps to index i in 'rest'; forward reinsertion there is a no-op.
        if (!reverse && insertAt == i) return null;

        var result = new List<OrientedTask>(n);
        result.AddRange(rest.GetRange(0, insertAt));
        result.AddRange(seg);
        result.AddRange(rest.GetRange(insertAt, rest.Count - insertAt));
        return result;
    }

    // ---- N6: flip a task orientation to cut route time ------------------------------------
    private bool OrientationFlip(LocalSolution sol)
    {
        RouteGeometry geo = sol.Geometry;
        TaskCatalog cat = sol.Catalog;
        foreach (RouteState r in sol.Routes)
        {
            for (int i = 0; i < r.Tasks.Count; i++)
            {
                if (!cat.CanReverse(r.Tasks[i].StreetId)) continue;
                long delta = geo.FlipDelta(r.Tasks, i);
                if (delta < 0)
                {
                    r.Tasks[i] = r.Tasks[i].Reversed();
                    r.Recompute(geo);
                    sol.RecomputeAggregates();
                    return true;
                }
            }
        }
        return false;
    }

    // ---- shared move application ----------------------------------------------------------
    private static (long delta, OrientedTask chosen) BestReplace(RouteGeometry geo, TaskCatalog cat,
        List<OrientedTask> list, int pos, OrientedTask incoming)
    {
        OrientedTask fwd = new(incoming.StreetId, true);
        long dF = geo.ReplaceDelta(list, pos, fwd);
        if (!cat.CanReverse(incoming.StreetId)) return (dF, fwd);
        OrientedTask rev = new(incoming.StreetId, false);
        long dR = geo.ReplaceDelta(list, pos, rev);
        return dR < dF ? (dR, rev) : (dF, fwd);
    }

    private static void ApplyInsert(LocalSolution sol, RouteState r, int pos, OrientedTask task, int sid)
    {
        r.Tasks.Insert(pos, task);
        r.Recompute(sol.Geometry);
        sol.Served.Add(sid);
        sol.UnservedOptionals.Remove(sid);
        sol.RecomputeAggregates();
    }

    private static void ApplyRemove(LocalSolution sol, RouteState r, int i, int sid, bool optional)
    {
        r.Tasks.RemoveAt(i);
        r.Recompute(sol.Geometry);
        sol.Served.Remove(sid);
        if (optional) sol.UnservedOptionals.Add(sid);
        sol.RecomputeAggregates();
    }

    private static void ApplyRelocate(LocalSolution sol, RouteState a, int i, RouteState b, int pos, OrientedTask task)
    {
        a.Tasks.RemoveAt(i);
        // Insertion index in b is independent of a (different list).
        b.Tasks.Insert(pos, task);
        a.Recompute(sol.Geometry);
        b.Recompute(sol.Geometry);
        sol.RecomputeAggregates();
    }
}
