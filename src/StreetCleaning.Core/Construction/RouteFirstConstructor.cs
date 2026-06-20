using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Construction;

/// <summary>
/// A route-first parallel cheapest-insertion constructor. Unlike Giant Tour + Split (which
/// forces each vehicle onto one contiguous tour segment), this builds the C vehicle routes
/// simultaneously and inserts each task into the capable route + position that increases time
/// the least, subject to capacity and the time limit T. It is the robust feasibility fallback
/// for instances where scarce vehicle types must serve geographically scattered streets
/// (e.g. few Large vehicles for many heavy streets), which the contiguous Split cannot encode.
/// </summary>
public sealed class RouteFirstConstructor
{
    private readonly SolverContext _ctx;
    private readonly Instance _instance;
    private readonly TaskCatalog _catalog;
    private readonly IShortestPathService _sp;

    public RouteFirstConstructor(SolverContext ctx)
    {
        _ctx = ctx;
        _instance = ctx.Instance;
        _catalog = ctx.Catalog;
        _sp = ctx.ShortestPaths;
    }

    private sealed class WorkRoute
    {
        public required VehicleType Type;
        public readonly List<OrientedTask> Tasks = new();
        public long Time;
    }

    /// <summary>
    /// Builds feasible routes, returning the best of two complementary strategies:
    /// (a) balanced greedy insertion of all mandatory streets, and
    /// (b) exact min-makespan partition enumeration for the scarce heavy class followed by
    /// greedy insertion of the rest. Strategy (b) rescues very tight, scarce-Large instances;
    /// strategy (a) often packs better when Large vehicles are not the bottleneck. Optionals are
    /// then added wherever they improve the objective.
    /// </summary>
    public SplitResult Construct(bool includeOptionals = true)
    {
        // Try a small matrix of complementary tactics and keep the best feasible plan.
        var candidates = new[]
        {
            Build(includeOptionals, enumerateHeavy: false, balance: false), // cheapest insertion
            Build(includeOptionals, enumerateHeavy: false, balance: true),  // load balancing
            Build(includeOptionals, enumerateHeavy: true, balance: true),   // scarce-class enumeration
            Build(includeOptionals, enumerateHeavy: true, balance: false),
        };

        SplitResult? best = null;
        foreach (var c in candidates)
        {
            if (!c.Feasible) continue;
            if (best is null || c.Value > best.Value) best = c;
        }
        return best ?? candidates[0];
    }

    private SplitResult Build(bool includeOptionals, bool enumerateHeavy, bool balance)
    {
        var routes = new WorkRoute[_instance.VehicleCount];
        for (int v = 0; v < routes.Length; v++)
            routes[v] = new WorkRoute { Type = _instance.Fleet[v] };

        int totalMandatory = _instance.MandatoryStreetIds.Length;

        if (enumerateHeavy)
        {
            // Assign the scarce heavy (req 30) class to the Large vehicles by exact min-makespan
            // partition enumeration so a feasible (often very tight) assignment is never missed.
            var heavy = _instance.MandatoryStreetIds
                .Where(s => _instance.Streets[s].Requirement == 30)
                .OrderByDescending(s => _instance.Streets[s].TraversalTime)
                .ToList();
            if (heavy.Count > 0)
            {
                var largeIdx = Enumerable.Range(0, routes.Length)
                    .Where(v => routes[v].Type == VehicleType.Large).ToArray();
                if (!AssignScarceClass(routes, heavy, largeIdx))
                    return SplitResult.Infeasible(totalMandatory);
            }

            var rest = _instance.MandatoryStreetIds
                .Where(s => _instance.Streets[s].Requirement != 30)
                .OrderByDescending(s => _instance.Streets[s].Requirement)
                .ThenByDescending(s => _instance.Streets[s].TraversalTime)
                .ToList();
            foreach (int sid in rest)
                if (!TryInsertBest(routes, sid, requireImprovement: false, balanceMakespan: balance))
                    return SplitResult.Infeasible(totalMandatory);
        }
        else
        {
            // Greedy over all mandatory, hardest (heaviest) first.
            var mandatory = _instance.MandatoryStreetIds
                .OrderByDescending(s => _instance.Streets[s].Requirement)
                .ThenByDescending(s => _instance.Streets[s].TraversalTime)
                .ToList();
            foreach (int sid in mandatory)
                if (!TryInsertBest(routes, sid, requireImprovement: false, balanceMakespan: balance))
                    return SplitResult.Infeasible(totalMandatory);
        }

        if (includeOptionals)
        {
            // Optionals: largest coverage first; insert only if net objective value is positive.
            var optionals = _instance.OptionalStreetIds
                .OrderByDescending(s => _instance.Streets[s].Length)
                .ToList();
            foreach (int sid in optionals)
                TryInsertBest(routes, sid, requireImprovement: true);
        }

        return ToSplitResult(routes);
    }

    /// <summary>
    /// Assigns a capacity class to its (usually scarce) capable vehicles. If the assignment
    /// search space k^n is small enough, every partition is enumerated and the min-makespan
    /// feasible one is chosen (each vehicle's set routed by nearest-neighbour). Otherwise it
    /// defers to balanced greedy insertion. Returns false only if no feasible assignment exists.
    /// </summary>
    private bool AssignScarceClass(WorkRoute[] routes, List<int> streetIds, int[] vehicleIdx)
    {
        int k = vehicleIdx.Length, n = streetIds.Count;
        if (k == 0) return false;

        // k^n guard (~2M assignments).
        bool enumerable = true;
        long combos = 1;
        for (int i = 0; i < n && enumerable; i++)
        {
            combos *= k;
            if (combos > 2_000_000) enumerable = false;
        }

        if (!enumerable)
        {
            foreach (int sid in streetIds)
                if (!TryInsertBest(routes, sid, requireImprovement: false, balanceMakespan: true))
                    return false;
            return true;
        }

        var sequencer = new TaskSequencer(_instance, _catalog, _sp);
        var assign = new int[n];
        long bestMakespan = long.MaxValue;
        int[]? bestAssign = null;

        while (true)
        {
            // Evaluate current assignment: route each vehicle's set, track makespan.
            var perVehicle = new List<int>[k];
            for (int v = 0; v < k; v++) perVehicle[v] = new List<int>();
            for (int i = 0; i < n; i++) perVehicle[assign[i]].Add(streetIds[i]);

            long makespan = 0;
            bool feasible = true;
            for (int v = 0; v < k && feasible; v++)
            {
                long t = RouteTime(sequencer.NearestNeighbour(perVehicle[v], _instance.Depot));
                if (t > _instance.TimeLimit) feasible = false;
                makespan = Math.Max(makespan, t);
            }
            if (feasible && makespan < bestMakespan)
            {
                bestMakespan = makespan;
                bestAssign = (int[])assign.Clone();
            }

            // Increment base-k counter.
            int p = 0;
            while (p < n && ++assign[p] == k) { assign[p] = 0; p++; }
            if (p == n) break;
        }

        if (bestAssign is null) return false;

        for (int v = 0; v < k; v++)
        {
            var ids = new List<int>();
            for (int i = 0; i < n; i++) if (bestAssign[i] == v) ids.Add(streetIds[i]);
            var seq = sequencer.NearestNeighbour(ids, _instance.Depot);
            WorkRoute route = routes[vehicleIdx[v]];
            route.Tasks.Clear();
            route.Tasks.AddRange(seq);
            route.Time = RouteTime(seq);
        }
        return true;
    }

    private long RouteTime(List<OrientedTask> seq)
    {
        if (seq.Count == 0) return 0;
        long t = Cap(_sp.Distance(_instance.Depot, _catalog.Entry(seq[0])));
        for (int i = 0; i < seq.Count; i++)
        {
            t += _catalog.TraversalTime(seq[i]);
            if (i > 0) t += Cap(_sp.Distance(_catalog.Exit(seq[i - 1]), _catalog.Entry(seq[i])));
        }
        t += Cap(_sp.Distance(_catalog.Exit(seq[^1]), _instance.Depot));
        return t;
    }

    private bool TryInsertBest(WorkRoute[] routes, int streetId, bool requireImprovement,
        bool balanceMakespan = false)
    {
        Street s = _instance.Streets[streetId];
        var orientations = s.TwoWay
            ? new[] { new OrientedTask(streetId, true), new OrientedTask(streetId, false) }
            : new[] { new OrientedTask(streetId, true) };

        WorkRoute? bestRoute = null;
        int bestPos = -1;
        OrientedTask bestTask = default;
        long bestDelta = long.MaxValue;
        long bestKey = long.MaxValue;

        foreach (WorkRoute route in routes)
        {
            if (!route.Type.CanClean(s.Requirement)) continue;

            for (int pos = 0; pos <= route.Tasks.Count; pos++)
            {
                int prevExit = pos == 0 ? _instance.Depot : _catalog.Exit(route.Tasks[pos - 1]);
                int nextEntry = pos == route.Tasks.Count ? _instance.Depot : _catalog.Entry(route.Tasks[pos]);
                long baseLink = Cap(_sp.Distance(prevExit, nextEntry));

                foreach (OrientedTask orient in orientations)
                {
                    int entry = _catalog.Entry(orient);
                    int exit = _catalog.Exit(orient);
                    long delta = _catalog.TraversalTime(orient)
                                 + Cap(_sp.Distance(prevExit, entry))
                                 + Cap(_sp.Distance(exit, nextEntry))
                                 - baseLink;
                    if (route.Time + delta > _instance.TimeLimit) continue;

                    // Balancing minimizes the resulting route time; otherwise minimize added time.
                    long key = balanceMakespan ? route.Time + delta : delta;
                    if (key < bestKey)
                    {
                        bestKey = key;
                        bestDelta = delta;
                        bestRoute = route;
                        bestPos = pos;
                        bestTask = orient;
                    }
                }
            }
        }

        if (bestRoute is null) return false;

        if (requireImprovement)
        {
            // Net objective value of cleaning this optional with the chosen vehicle.
            double coverageGain = _instance.LMax > 0 ? s.Length / _instance.LMax : 0;
            double wasteCost = _instance.WMax > 0
                ? (bestRoute.Type.Capacity() - s.Requirement) * s.LengthKm / _instance.WMax
                : 0;
            double value = _instance.Alpha * coverageGain - (1 - _instance.Alpha) * wasteCost;
            if (value <= 0) return false;
        }

        bestRoute.Tasks.Insert(bestPos, bestTask);
        bestRoute.Time += bestDelta;
        return true;
    }

    private SplitResult ToSplitResult(WorkRoute[] routes)
    {
        var splitRoutes = new List<SplitRoute>();
        double totalValue = 0;
        int served = 0;
        foreach (WorkRoute r in routes)
        {
            if (r.Tasks.Count == 0) continue;
            double length = 0, waste = 0;
            foreach (OrientedTask t in r.Tasks)
            {
                length += _catalog.Length(t);
                waste += (r.Type.Capacity() - _catalog.Requirement(t)) * _catalog.LengthKm(t);
            }
            served += r.Tasks.Count;

            double coverage = _instance.LMax > 0 ? length / _instance.LMax : 0;
            double wasteTerm = _instance.WMax > 0 ? waste / _instance.WMax : 0;
            totalValue += _instance.Alpha * coverage - (1 - _instance.Alpha) * wasteTerm;

            splitRoutes.Add(new SplitRoute(r.Type, new List<OrientedTask>(r.Tasks), r.Time, length, waste));
        }

        return new SplitResult(splitRoutes, feasible: true, totalValue, served, served);
    }

    private long Cap(long d) => d == ShortestPathResult.Unreachable ? TaskSequencer.Big : d;
}
