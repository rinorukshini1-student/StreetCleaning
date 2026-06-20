using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.ShortestPaths;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Construction;

/// <summary>
/// Builds initial Giant Tours with a variety of heuristics. Every tour always contains all
/// mandatory streets; optional streets are included per the caller's request. Orientation of
/// two-way streets is chosen to minimize the connection (deadhead) cost from the previous task.
/// </summary>
public sealed class GiantTourGenerator
{
    private const long Big = 1_000_000_000L; // finite stand-in for an unreachable distance

    private readonly Instance _instance;
    private readonly TaskCatalog _catalog;
    private readonly IShortestPathService _sp;
    private readonly Rng _rng;

    public GiantTourGenerator(Instance instance, TaskCatalog catalog, IShortestPathService sp, Rng rng)
    {
        _instance = instance;
        _catalog = catalog;
        _sp = sp;
        _rng = rng;
    }

    /// <summary>Builds a Giant Tour using the given strategy and optional-inclusion choice.</summary>
    public GiantTour Build(ConstructionStrategy strategy, bool includeAllOptionals = true)
    {
        var ids = SelectStreetIds(strategy, includeAllOptionals);
        List<OrientedTask> seq = strategy switch
        {
            ConstructionStrategy.RuralPostman => RuralPostman(ids),
            ConstructionStrategy.NearestTask => NearestNeighbour(ids, candidateListSize: 1),
            ConstructionStrategy.RandomizedGreedy => NearestNeighbour(ids, candidateListSize: 3),
            ConstructionStrategy.RegretInsertion => Insertion(ids, InsertionRule.Regret2),
            ConstructionStrategy.FarthestInsertion => Insertion(ids, InsertionRule.Farthest),
            ConstructionStrategy.SavingsBased => ChainInOrder(SavingsOrder(ids)),
            ConstructionStrategy.CoverageFirst => ChainInOrder(SortBy(ids, s => -(double)_instance.Streets[s].Length)),
            ConstructionStrategy.EfficiencyFirst => ChainInOrder(SortBy(ids, s => _instance.Streets[s].Requirement)),
            ConstructionStrategy.DifficultMandatoryFirst => DifficultMandatoryFirst(ids),
            ConstructionStrategy.VehicleScarcityFirst => ChainInOrder(SortBy(ids, s => -_instance.Streets[s].Requirement)),
            ConstructionStrategy.ClusterFirst => ClusterFirst(ids),
            _ => NearestNeighbour(ids, 1),
        };
        return new GiantTour(seq);
    }

    /// <summary>
    /// Generates a structurally diverse set of Giant Tours by cycling through strategies and
    /// varying optional inclusion and the RNG stream.
    /// </summary>
    public List<GiantTour> GenerateDiverse(int count)
    {
        var strategies = Enum.GetValues<ConstructionStrategy>();
        var result = new List<GiantTour>(count);
        for (int i = 0; i < count; i++)
        {
            var strat = strategies[i % strategies.Length];
            // Always include every cleanable street: the Split chooses which optionals to serve,
            // so all individuals are permutations of the same set (clean recombination).
            result.Add(Build(strat, includeAllOptionals: true));
        }
        return result;
    }

    // ---- street-id selection -------------------------------------------------------------

    private List<int> SelectStreetIds(ConstructionStrategy strategy, bool includeAllOptionals)
    {
        var ids = new List<int>(_catalog.CleanableCount);
        foreach (var t in _catalog.MandatoryTasks) ids.Add(t.StreetId);

        if (_catalog.OptionalTasks.Length == 0) return ids;

        if (includeAllOptionals)
        {
            foreach (var t in _catalog.OptionalTasks) ids.Add(t.StreetId);
        }
        else
        {
            // Include a random ~half of optionals to diversify and ease feasibility.
            foreach (var t in _catalog.OptionalTasks)
                if (_rng.NextBool(0.5)) ids.Add(t.StreetId);
        }
        return ids;
    }

    // ---- core sequencing helpers ---------------------------------------------------------

    private long Cap(long d) => d == ShortestPathResult.Unreachable ? Big : d;

    /// <summary>Best legal orientation of a street to enter from <paramref name="from"/>.</summary>
    private (OrientedTask task, long cost) BestApproach(int from, int streetId)
    {
        Street s = _instance.Streets[streetId];
        long forward = Cap(_sp.Distance(from, s.A)); // entry A
        var best = (task: new OrientedTask(streetId, true), cost: forward);
        if (s.TwoWay)
        {
            long backward = Cap(_sp.Distance(from, s.B)); // entry B
            if (backward < best.cost) best = (new OrientedTask(streetId, false), backward);
        }
        return best;
    }

    private List<OrientedTask> NearestNeighbour(List<int> ids, int candidateListSize)
    {
        var remaining = new List<int>(ids);
        var seq = new List<OrientedTask>(ids.Count);
        int cur = _instance.Depot;

        while (remaining.Count > 0)
        {
            // Rank remaining by approach cost from current node.
            remaining.Sort((a, b) => BestApproach(cur, a).cost.CompareTo(BestApproach(cur, b).cost));
            int pick = candidateListSize <= 1 ? 0 : _rng.Next(Math.Min(candidateListSize, remaining.Count));
            int streetId = remaining[pick];
            remaining.RemoveAt(pick);

            var (task, _) = BestApproach(cur, streetId);
            seq.Add(task);
            cur = _catalog.Exit(task);
        }
        return seq;
    }

    private List<OrientedTask> ChainInOrder(List<int> orderedIds)
    {
        var seq = new List<OrientedTask>(orderedIds.Count);
        int cur = _instance.Depot;
        foreach (int streetId in orderedIds)
        {
            var (task, _) = BestApproach(cur, streetId);
            seq.Add(task);
            cur = _catalog.Exit(task);
        }
        return seq;
    }

    private List<int> SortBy(List<int> ids, Func<int, double> key)
    {
        var copy = new List<int>(ids);
        copy.Sort((a, b) => key(a).CompareTo(key(b)));
        return copy;
    }

    private List<int> SavingsOrder(List<int> ids)
    {
        // Savings-style: chain the streets whose round trips from the depot are most expensive
        // first, since merging them into shared routes yields the largest savings.
        return SortBy(ids, s =>
        {
            Street st = _instance.Streets[s];
            long round = Cap(_sp.Distance(_instance.Depot, st.A)) + Cap(_sp.Distance(st.B, _instance.Depot));
            return -round;
        });
    }

    private List<OrientedTask> RuralPostman(List<int> ids)
    {
        // Required (mandatory) edges first via nearest-neighbour, then optionals by proximity.
        var mandatorySet = new HashSet<int>(_instance.MandatoryStreetIds);
        var mandatory = ids.Where(mandatorySet.Contains).ToList();
        var optional = ids.Where(id => !mandatorySet.Contains(id)).ToList();

        var seq = NearestNeighbour(mandatory, candidateListSize: 1);
        int cur = seq.Count > 0 ? _catalog.Exit(seq[^1]) : _instance.Depot;

        var remaining = new List<int>(optional);
        while (remaining.Count > 0)
        {
            remaining.Sort((a, b) => BestApproach(cur, a).cost.CompareTo(BestApproach(cur, b).cost));
            int streetId = remaining[0];
            remaining.RemoveAt(0);
            var (task, _) = BestApproach(cur, streetId);
            seq.Add(task);
            cur = _catalog.Exit(task);
        }
        return seq;
    }

    private List<OrientedTask> DifficultMandatoryFirst(List<int> ids)
    {
        var mandatorySet = new HashSet<int>(_instance.MandatoryStreetIds);
        // Heavy mandatory streets are the hardest to satisfy → place them first.
        var ordered = SortBy(ids, s =>
        {
            Street st = _instance.Streets[s];
            double mandatoryRank = mandatorySet.Contains(s) ? 0 : 1;
            double reqRank = -st.Requirement; // heavier first within group
            return mandatoryRank * 100 + reqRank;
        });
        return ChainInOrder(ordered);
    }

    private List<OrientedTask> ClusterFirst(List<int> ids)
    {
        if (ids.Count <= 2) return NearestNeighbour(ids, 1);

        // Large instances: graph-distance clustering (Section 20); small: legacy spread-seed buckets.
        if (ids.Count >= 150)
        {
            var clusterer = new StreetClusterer(_instance, _sp);
            var clusterBuckets = clusterer.Cluster(ids, StreetClusterer.SuggestClusterCount(_instance));
            var clusterSeq = new List<OrientedTask>(ids.Count);
            int clusterCur = _instance.Depot;
            foreach (var bucket in clusterBuckets)
            {
                foreach (var task in NearestNeighbourFrom(bucket, clusterCur))
                {
                    clusterSeq.Add(task);
                    clusterCur = _catalog.Exit(task);
                }
            }
            return clusterSeq;
        }

        // Pick spread-out seeds, assign each street to its nearest seed by shortest path,
        // then nearest-neighbour within each cluster and concatenate clusters.
        int clusterCount = Math.Clamp((int)Math.Sqrt(ids.Count), 2, Math.Max(2, _instance.VehicleCount));
        var seeds = PickSpreadSeeds(ids, clusterCount);
        var buckets = new List<int>[seeds.Count];
        for (int c = 0; c < seeds.Count; c++) buckets[c] = new List<int>();

        foreach (int id in ids)
        {
            int entry = _instance.Streets[id].A;
            int best = 0;
            long bestDist = long.MaxValue;
            for (int c = 0; c < seeds.Count; c++)
            {
                long d = Cap(_sp.Distance(seeds[c], entry));
                if (d < bestDist) { bestDist = d; best = c; }
            }
            buckets[best].Add(id);
        }

        var seq = new List<OrientedTask>(ids.Count);
        int cur = _instance.Depot;
        foreach (var bucket in buckets)
        {
            foreach (var task in NearestNeighbourFrom(bucket, cur))
            {
                seq.Add(task);
                cur = _catalog.Exit(task);
            }
        }
        return seq;
    }

    private List<int> PickSpreadSeeds(List<int> ids, int k)
    {
        var seeds = new List<int> { _instance.Streets[ids[0]].A };
        while (seeds.Count < k)
        {
            int bestNode = -1;
            long bestMinDist = -1;
            foreach (int id in ids)
            {
                int node = _instance.Streets[id].A;
                long minToSeeds = long.MaxValue;
                foreach (int seed in seeds)
                    minToSeeds = Math.Min(minToSeeds, Cap(_sp.Distance(seed, node)));
                if (minToSeeds > bestMinDist) { bestMinDist = minToSeeds; bestNode = node; }
            }
            if (bestNode < 0) break;
            seeds.Add(bestNode);
        }
        return seeds;
    }

    private List<OrientedTask> NearestNeighbourFrom(List<int> ids, int start)
    {
        var remaining = new List<int>(ids);
        var seq = new List<OrientedTask>(ids.Count);
        int cur = start;
        while (remaining.Count > 0)
        {
            remaining.Sort((a, b) => BestApproach(cur, a).cost.CompareTo(BestApproach(cur, b).cost));
            int streetId = remaining[0];
            remaining.RemoveAt(0);
            var (task, _) = BestApproach(cur, streetId);
            seq.Add(task);
            cur = _catalog.Exit(task);
        }
        return seq;
    }

    // ---- insertion heuristics ------------------------------------------------------------

    private enum InsertionRule { Regret2, Farthest }

    private List<OrientedTask> Insertion(List<int> ids, InsertionRule rule)
    {
        // Guard the O(n^2)–O(n^3) insertion heuristics on very large task sets.
        if (ids.Count > 600)
            return NearestNeighbour(ids, candidateListSize: 1);

        var seq = new List<OrientedTask>(ids.Count);
        var remaining = new HashSet<int>(ids);

        // Seed with the task whose entry is closest to the depot.
        int seed = ids[0];
        long seedCost = long.MaxValue;
        foreach (int id in ids)
        {
            long c = BestApproach(_instance.Depot, id).cost;
            if (c < seedCost) { seedCost = c; seed = id; }
        }
        seq.Add(BestApproach(_instance.Depot, seed).task);
        remaining.Remove(seed);

        while (remaining.Count > 0)
        {
            int chosenId = -1;
            int chosenPos = -1;
            OrientedTask chosenTask = default;
            double chosenScore = double.NegativeInfinity;

            foreach (int id in remaining)
            {
                var (bestPos, bestTask, bestDelta, secondDelta) = BestInsertion(seq, id);
                double score = rule switch
                {
                    InsertionRule.Regret2 => secondDelta - bestDelta, // maximize regret
                    InsertionRule.Farthest => bestDelta,              // maximize the (minimal) insertion cost
                    _ => -bestDelta,
                };
                if (score > chosenScore)
                {
                    chosenScore = score;
                    chosenId = id;
                    chosenPos = bestPos;
                    chosenTask = bestTask;
                }
            }

            seq.Insert(chosenPos, chosenTask);
            remaining.Remove(chosenId);
        }
        return seq;
    }

    private (int pos, OrientedTask task, double bestDelta, double secondDelta) BestInsertion(
        List<OrientedTask> seq, int streetId)
    {
        double best = double.PositiveInfinity, second = double.PositiveInfinity;
        int bestPos = 0;
        OrientedTask bestTask = new(streetId, true);

        Street s = _instance.Streets[streetId];
        var orientations = s.TwoWay
            ? new[] { new OrientedTask(streetId, true), new OrientedTask(streetId, false) }
            : new[] { new OrientedTask(streetId, true) };

        for (int pos = 0; pos <= seq.Count; pos++)
        {
            int prevExit = pos == 0 ? _instance.Depot : _catalog.Exit(seq[pos - 1]);
            int nextEntry = pos == seq.Count ? _instance.Depot : _catalog.Entry(seq[pos]);
            long baseLink = Cap(_sp.Distance(prevExit, nextEntry));

            foreach (var orient in orientations)
            {
                int entry = _catalog.Entry(orient);
                int exit = _catalog.Exit(orient);
                double delta = Cap(_sp.Distance(prevExit, entry)) + Cap(_sp.Distance(exit, nextEntry)) - baseLink;
                if (delta < best)
                {
                    second = best;
                    best = delta;
                    bestPos = pos;
                    bestTask = orient;
                }
                else if (delta < second)
                {
                    second = delta;
                }
            }
        }

        if (double.IsPositiveInfinity(second)) second = best;
        return (bestPos, bestTask, best, second);
    }
}
