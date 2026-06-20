using StreetCleaning.Core.Model;
using StreetCleaning.Core.Scoring;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.LocalSearch;

/// <summary>
/// A mutable, route-centric solution used by the VND. It holds one <see cref="RouteState"/> per
/// available vehicle (idle vehicles included so the search can fill them), the set of served
/// streets and the unserved optionals, plus cached aggregate length/waste/time. All neighborhood
/// moves update these caches incrementally so the objective is O(1) to read.
/// </summary>
public sealed class LocalSolution
{
    private readonly Instance _instance;
    private readonly RouteGeometry _geo;
    private readonly TaskCatalog _catalog;

    private LocalSolution(Instance instance, RouteGeometry geo, TaskCatalog catalog, List<RouteState> routes,
        HashSet<int> served, HashSet<int> unservedOptionals)
    {
        _instance = instance;
        _geo = geo;
        _catalog = catalog;
        Routes = routes;
        Served = served;
        UnservedOptionals = unservedOptionals;
        RecomputeAggregates();
    }

    public List<RouteState> Routes { get; }

    public HashSet<int> Served { get; }

    public HashSet<int> UnservedOptionals { get; }

    public RouteGeometry Geometry => _geo;

    public TaskCatalog Catalog => _catalog;

    public int TimeLimit => _instance.TimeLimit;

    public double Length { get; private set; }

    public double Waste { get; private set; }

    public long TotalTime { get; private set; }

    /// <summary>Official objective: α·coverage + (1−α)·efficiency.</summary>
    public double Objective()
    {
        double coverage = _instance.LMax > 0 ? Length / _instance.LMax : 1.0;
        double efficiency = _instance.WMax > 0 ? 1.0 - Waste / _instance.WMax : 1.0;
        return _instance.Alpha * coverage + (1.0 - _instance.Alpha) * efficiency;
    }

    public double Alpha => _instance.Alpha;

    public double LMax => _instance.LMax;

    public double WMax => _instance.WMax;

    /// <summary>
    /// Builds a local solution from a Split result, padding the fleet with idle vehicles so the
    /// VND can move tasks onto currently-unused capacity (key for spreading scattered optionals).
    /// </summary>
    public static LocalSolution FromSplit(SolverContext ctx, RouteGeometry geo, SplitResult split)
    {
        Instance instance = ctx.Instance;
        TaskCatalog catalog = ctx.Catalog;

        var routes = new List<RouteState>();
        int small = 0, medium = 0, large = 0;
        var served = new HashSet<int>();
        foreach (SplitRoute r in split.Routes)
        {
            if (r.Tasks.Count == 0) continue;
            var rs = new RouteState(r.Type, new List<OrientedTask>(r.Tasks));
            rs.Recompute(geo);
            routes.Add(rs);
            foreach (OrientedTask t in r.Tasks) served.Add(t.StreetId);
            switch (r.Type)
            {
                case VehicleType.Small: small++; break;
                case VehicleType.Medium: medium++; break;
                case VehicleType.Large: large++; break;
            }
        }

        AddIdle(routes, geo, VehicleType.Small, instance.SmallCount - small);
        AddIdle(routes, geo, VehicleType.Medium, instance.MediumCount - medium);
        AddIdle(routes, geo, VehicleType.Large, instance.LargeCount - large);

        var unserved = new HashSet<int>();
        foreach (int sid in instance.OptionalStreetIds)
            if (!served.Contains(sid)) unserved.Add(sid);

        return new LocalSolution(instance, geo, catalog, routes, served, unserved);
    }

    private static void AddIdle(List<RouteState> routes, RouteGeometry geo, VehicleType type, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var rs = new RouteState(type, new List<OrientedTask>());
            rs.Recompute(geo);
            routes.Add(rs);
        }
    }

    public void RecomputeAggregates()
    {
        double len = 0, waste = 0;
        long time = 0;
        foreach (RouteState r in Routes)
        {
            len += r.Length;
            waste += r.Waste;
            time += r.Time;
        }
        Length = len;
        Waste = waste;
        TotalTime = time;
    }

    /// <summary>Materializes a Split result containing only the non-empty routes.</summary>
    public SplitResult ToSplitResult()
    {
        var routes = new List<SplitRoute>();
        int count = 0;
        foreach (RouteState r in Routes)
        {
            if (r.Tasks.Count == 0) continue;
            routes.Add(new SplitRoute(r.Type, new List<OrientedTask>(r.Tasks), r.Time, r.Length, r.Waste));
            count += r.Tasks.Count;
        }
        double value = Objective();
        return new SplitResult(routes, feasible: true, value, count, _catalog.CleanableCount);
    }

    /// <summary>Concatenates route tasks then appends every unserved street to keep a full genotype.</summary>
    public GiantTour ToGiantTour()
    {
        var tasks = new List<OrientedTask>();
        foreach (RouteState r in Routes) tasks.AddRange(r.Tasks);
        foreach (int sid in UnservedOptionals) tasks.Add(_catalog.DefaultTask(sid));
        // mandatory are always served, but guard the invariant anyway.
        foreach (int sid in _instance.MandatoryStreetIds)
            if (!Served.Contains(sid)) tasks.Add(_catalog.DefaultTask(sid));
        return new GiantTour(tasks);
    }

    public ScoreBreakdown Score() => Evaluator.FromTotals(_instance, Length, Waste, Served.Count);

    public bool AllMandatoryServed()
    {
        foreach (int sid in _instance.MandatoryStreetIds)
            if (!Served.Contains(sid)) return false;
        return true;
    }

    /// <summary>Deep copy for ruin-and-recreate trial solutions.</summary>
    public LocalSolution Clone()
    {
        var routes = new List<RouteState>(Routes.Count);
        foreach (RouteState r in Routes) routes.Add(r.Clone());
        var clone = new LocalSolution(_instance, _geo, _catalog,
            routes, new HashSet<int>(Served), new HashSet<int>(UnservedOptionals));
        return clone;
    }

    /// <summary>Removes the task at position <paramref name="i"/> of route <paramref name="r"/> and
    /// returns its street id; optionals re-enter the unserved pool.</summary>
    public int RemoveTask(RouteState r, int i)
    {
        int sid = r.Tasks[i].StreetId;
        r.Tasks.RemoveAt(i);
        r.Recompute(_geo);
        Served.Remove(sid);
        if (!_catalog.IsMandatory(sid)) UnservedOptionals.Add(sid);
        RecomputeAggregates();
        return sid;
    }

    /// <summary>Locates and removes a served street wherever it sits; returns false if absent.</summary>
    public bool RemoveStreet(int sid)
    {
        foreach (RouteState r in Routes)
        {
            for (int i = 0; i < r.Tasks.Count; i++)
            {
                if (r.Tasks[i].StreetId == sid)
                {
                    RemoveTask(r, i);
                    return true;
                }
            }
        }
        return false;
    }

    public void ApplyInsertion(int sid, in InsertionMove move)
    {
        move.Route.Tasks.Insert(move.Pos, move.Task);
        move.Route.Recompute(_geo);
        Served.Add(sid);
        UnservedOptionals.Remove(sid);
        RecomputeAggregates();
    }

    /// <summary>Best feasible insertion of an unserved street across all capable routes (by
    /// objective gain, ties broken by least added time). <see cref="InsertionMove.Found"/> is
    /// false when no route can host it within the time limit.</summary>
    public InsertionMove BestInsertion(int sid)
    {
        double normLen = LMax > 0 ? Alpha / LMax : 0;
        double normWaste = WMax > 0 ? (1 - Alpha) / WMax : 0;
        int req = _catalog.Requirement(_catalog.DefaultTask(sid));
        double km = _catalog.LengthKm(_catalog.DefaultTask(sid));
        double len = _catalog.Length(_catalog.DefaultTask(sid));
        bool canRev = _catalog.CanReverse(sid);

        InsertionMove best = InsertionMove.None;
        foreach (RouteState r in Routes)
        {
            if (!r.Type.CanClean(req)) continue;
            double dObj = len * normLen - (r.Capacity - req) * km * normWaste;
            for (int pos = 0; pos <= r.Tasks.Count; pos++)
            {
                Consider(ref best, r, pos, new OrientedTask(sid, true), dObj);
                if (canRev) Consider(ref best, r, pos, new OrientedTask(sid, false), dObj);
            }
        }
        return best;
    }

    /// <summary>All feasible insertions of a street, sorted by descending objective gain (used by
    /// regret repair to compare a task's best option against its alternatives).</summary>
    public List<InsertionMove> FeasibleInsertions(int sid)
    {
        double normLen = LMax > 0 ? Alpha / LMax : 0;
        double normWaste = WMax > 0 ? (1 - Alpha) / WMax : 0;
        int req = _catalog.Requirement(_catalog.DefaultTask(sid));
        double km = _catalog.LengthKm(_catalog.DefaultTask(sid));
        double len = _catalog.Length(_catalog.DefaultTask(sid));
        bool canRev = _catalog.CanReverse(sid);

        var moves = new List<InsertionMove>();
        foreach (RouteState r in Routes)
        {
            if (!r.Type.CanClean(req)) continue;
            double dObj = len * normLen - (r.Capacity - req) * km * normWaste;
            for (int pos = 0; pos <= r.Tasks.Count; pos++)
            {
                AddIfFeasible(moves, r, pos, new OrientedTask(sid, true), dObj);
                if (canRev) AddIfFeasible(moves, r, pos, new OrientedTask(sid, false), dObj);
            }
        }
        moves.Sort(static (a, b) => b.DeltaObj != a.DeltaObj
            ? b.DeltaObj.CompareTo(a.DeltaObj)
            : a.DeltaTime.CompareTo(b.DeltaTime));
        return moves;
    }

    private void Consider(ref InsertionMove best, RouteState r, int pos, OrientedTask task, double dObj)
    {
        long dTime = _geo.InsertDelta(r.Tasks, pos, task);
        if (r.Time + dTime > _instance.TimeLimit) return;
        if (!best.Found
            || dObj > best.DeltaObj + 1e-12
            || (Math.Abs(dObj - best.DeltaObj) <= 1e-12 && dTime < best.DeltaTime))
        {
            best = new InsertionMove(r, pos, task, dObj, dTime, true);
        }
    }

    private void AddIfFeasible(List<InsertionMove> moves, RouteState r, int pos, OrientedTask task, double dObj)
    {
        long dTime = _geo.InsertDelta(r.Tasks, pos, task);
        if (r.Time + dTime > _instance.TimeLimit) return;
        moves.Add(new InsertionMove(r, pos, task, dObj, dTime, true));
    }
}

/// <summary>A candidate insertion of one street into a route at a position and orientation.</summary>
public readonly record struct InsertionMove(
    RouteState Route, int Pos, OrientedTask Task, double DeltaObj, long DeltaTime, bool Found)
{
    public static readonly InsertionMove None = new(null!, -1, default, double.NegativeInfinity, long.MaxValue, false);
}
