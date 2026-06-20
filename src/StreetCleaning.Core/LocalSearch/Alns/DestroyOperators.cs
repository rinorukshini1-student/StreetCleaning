using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.LocalSearch.Alns;

/// <summary>A "ruin" operator: removes a set of served streets, appending their ids to
/// <paramref name="removed"/> for the subsequent repair.</summary>
public interface IDestroyOperator
{
    string Name { get; }
    void Destroy(LocalSolution sol, int count, Rng rng, List<int> removed);
}

/// <summary>Removes <c>count</c> uniformly-random served streets.</summary>
public sealed class RandomRemoval : IDestroyOperator
{
    public string Name => "random";

    public void Destroy(LocalSolution sol, int count, Rng rng, List<int> removed)
    {
        var ids = new List<int>(sol.Served);
        rng.Shuffle(ids);
        int k = Math.Min(count, ids.Count);
        for (int i = 0; i < k; i++)
            if (sol.RemoveStreet(ids[i])) removed.Add(ids[i]);
    }
}

/// <summary>Removes the streets whose presence contributes least to the objective (high water
/// waste relative to coverage), with a randomized bias toward the worst.</summary>
public sealed class WorstRemoval : IDestroyOperator
{
    public string Name => "worst";

    public void Destroy(LocalSolution sol, int count, Rng rng, List<int> removed)
    {
        double normLen = sol.LMax > 0 ? sol.Alpha / sol.LMax : 0;
        double normWaste = sol.WMax > 0 ? (1 - sol.Alpha) / sol.WMax : 0;
        TaskCatalog cat = sol.Catalog;

        var entries = new List<(int sid, double contribution)>();
        foreach (RouteState r in sol.Routes)
            foreach (OrientedTask t in r.Tasks)
            {
                double contrib = cat.Length(t) * normLen - (r.Capacity - cat.Requirement(t)) * cat.LengthKm(t) * normWaste;
                entries.Add((t.StreetId, contrib));
            }

        entries.Sort(static (a, b) => a.contribution.CompareTo(b.contribution));

        int k = Math.Min(count, entries.Count);
        for (int c = 0; c < k && entries.Count > 0; c++)
        {
            // Bias selection toward the front (worst) of the list.
            int idx = (int)(Math.Pow(rng.NextDouble(), 4) * entries.Count);
            if (idx >= entries.Count) idx = entries.Count - 1;
            int sid = entries[idx].sid;
            entries.RemoveAt(idx);
            if (sol.RemoveStreet(sid)) removed.Add(sid);
        }
    }
}

/// <summary>Shaw / related removal: removes a seed street and the streets most "related" to it
/// (spatially close and similar requirement), creating a localized hole that repair can re-stitch
/// more profitably than scattered random removals.</summary>
public sealed class RelatedRemoval : IDestroyOperator
{
    public string Name => "related";

    public void Destroy(LocalSolution sol, int count, Rng rng, List<int> removed)
    {
        var served = new List<int>(sol.Served);
        if (served.Count == 0) return;

        int seed = served[rng.Next(served.Count)];
        if (sol.RemoveStreet(seed)) removed.Add(seed);

        RouteGeometry geo = sol.Geometry;
        TaskCatalog cat = sol.Catalog;
        OrientedTask st = cat.DefaultTask(seed);
        int seedEntry = cat.Entry(st), seedExit = cat.Exit(st), seedReq = cat.Requirement(st);

        var rel = new List<(int sid, double dist)>();
        foreach (int sid in served)
        {
            if (sid == seed) continue;
            OrientedTask t = cat.DefaultTask(sid);
            double spatial = geo.Dist(seedExit, cat.Entry(t)) + geo.Dist(cat.Exit(t), seedEntry);
            double reqPenalty = Math.Abs(seedReq - cat.Requirement(t)) * 50.0;
            rel.Add((sid, spatial + reqPenalty));
        }
        rel.Sort(static (a, b) => a.dist.CompareTo(b.dist));

        int k = Math.Min(count - 1, rel.Count);
        for (int c = 0; c < k && rel.Count > 0; c++)
        {
            int idx = (int)(Math.Pow(rng.NextDouble(), 4) * rel.Count);
            if (idx >= rel.Count) idx = rel.Count - 1;
            int sid = rel[idx].sid;
            rel.RemoveAt(idx);
            if (sol.RemoveStreet(sid)) removed.Add(sid);
        }
    }
}

/// <summary>Empties one randomly-chosen non-empty route, freeing a whole vehicle for re-routing.</summary>
public sealed class RouteRemoval : IDestroyOperator
{
    public string Name => "route";

    public void Destroy(LocalSolution sol, int count, Rng rng, List<int> removed)
    {
        var nonEmpty = new List<RouteState>();
        foreach (RouteState r in sol.Routes)
            if (r.Tasks.Count > 0) nonEmpty.Add(r);
        if (nonEmpty.Count == 0) return;

        RouteState target = nonEmpty[rng.Next(nonEmpty.Count)];
        var ids = new List<int>(target.Tasks.Count);
        foreach (OrientedTask t in target.Tasks) ids.Add(t.StreetId);
        foreach (int sid in ids)
            if (sol.RemoveStreet(sid)) removed.Add(sid);
    }
}
