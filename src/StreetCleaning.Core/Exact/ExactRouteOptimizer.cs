using StreetCleaning.Core.LocalSearch;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Exact;

/// <summary>
/// Computes the exact minimum-time route through a fixed set of tasks: a Held–Karp dynamic program
/// over subsets that also chooses each task's traversal orientation (two states for two-way
/// streets, one for one-way). The route is a closed walk depot → tasks → depot. Because a route's
/// coverage and water waste depend only on its task <em>set</em>, the optimal ordering minimizes
/// time and therefore maximizes the slack available for serving more optionals or reassigning
/// streets to smaller vehicles. Used only for routes up to a small task count where 2^n is
/// tractable; larger routes are left to VND.
/// </summary>
public sealed class ExactRouteOptimizer
{
    private readonly RouteGeometry _geo;
    private readonly int _maxTasks;

    public ExactRouteOptimizer(RouteGeometry geo, int maxTasks)
    {
        _geo = geo;
        _maxTasks = maxTasks;
    }

    public int MaxTasks => _maxTasks;

    /// <summary>Returns the optimal ordering/orientation and its time, or null when the route is
    /// trivial (&lt; 2 tasks) or too large for the exact DP.</summary>
    public (List<OrientedTask> order, long time)? Optimize(IReadOnlyList<OrientedTask> tasks)
    {
        int n = tasks.Count;
        if (n < 2 || n > _maxTasks) return null;

        TaskCatalog cat = _geo.Catalog;
        int depot = _geo.Depot;
        const long INF = long.MaxValue / 4;

        // Orientation options and their resolved entry/exit/traversal per task.
        var opts = new OrientedTask[n][];
        var entry = new int[n][];
        var exit = new int[n][];
        var trav = new long[n][];
        for (int i = 0; i < n; i++)
        {
            int sid = tasks[i].StreetId;
            opts[i] = cat.CanReverse(sid)
                ? new[] { new OrientedTask(sid, true), new OrientedTask(sid, false) }
                : new[] { new OrientedTask(sid, true) };
            int k = opts[i].Length;
            entry[i] = new int[k];
            exit[i] = new int[k];
            trav[i] = new long[k];
            for (int o = 0; o < k; o++)
            {
                entry[i][o] = cat.Entry(opts[i][o]);
                exit[i][o] = cat.Exit(opts[i][o]);
                trav[i][o] = cat.TraversalTime(opts[i][o]);
            }
        }

        int states = n * 2;
        int masks = 1 << n;
        var dp = new long[masks][];
        var par = new int[masks][];
        for (int m = 0; m < masks; m++)
        {
            dp[m] = new long[states];
            par[m] = new int[states];
            Array.Fill(dp[m], INF);
            Array.Fill(par[m], -1);
        }

        for (int i = 0; i < n; i++)
            for (int o = 0; o < opts[i].Length; o++)
                dp[1 << i][i * 2 + o] = _geo.Dist(depot, entry[i][o]) + trav[i][o];

        for (int mask = 1; mask < masks; mask++)
        {
            long[] dpm = dp[mask];
            for (int i = 0; i < n; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                for (int o = 0; o < opts[i].Length; o++)
                {
                    long cur = dpm[i * 2 + o];
                    if (cur >= INF) continue;
                    int exitNode = exit[i][o];
                    for (int j = 0; j < n; j++)
                    {
                        if ((mask & (1 << j)) != 0) continue;
                        int nmask = mask | (1 << j);
                        long[] dpn = dp[nmask];
                        int[] parn = par[nmask];
                        for (int oj = 0; oj < opts[j].Length; oj++)
                        {
                            long nc = cur + _geo.Dist(exitNode, entry[j][oj]) + trav[j][oj];
                            int idx = j * 2 + oj;
                            if (nc < dpn[idx])
                            {
                                dpn[idx] = nc;
                                parn[idx] = i * 2 + o;
                            }
                        }
                    }
                }
            }
        }

        int full = masks - 1;
        long best = INF;
        int bestState = -1;
        for (int i = 0; i < n; i++)
            for (int o = 0; o < opts[i].Length; o++)
            {
                long cur = dp[full][i * 2 + o];
                if (cur >= INF) continue;
                long tot = cur + _geo.Dist(exit[i][o], depot);
                if (tot < best)
                {
                    best = tot;
                    bestState = i * 2 + o;
                }
            }

        if (bestState < 0) return null;

        var rev = new List<OrientedTask>(n);
        int maskCur = full, st = bestState;
        while (st >= 0)
        {
            int i = st / 2, o = st % 2;
            rev.Add(opts[i][o]);
            int prev = par[maskCur][st];
            maskCur ^= 1 << i;
            st = prev;
        }
        rev.Reverse();
        return (rev, best);
    }
}
