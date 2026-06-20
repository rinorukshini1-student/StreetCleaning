using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Memetic;

/// <summary>
/// Recombination and mutation operators on Giant Tours. All individuals are permutations of the
/// same street set, so Order Crossover (OX) yields a valid child (every street exactly once);
/// orientations are inherited from the contributing parent (always legal). Mutations perturb the
/// order (and two-way orientations) to maintain diversity.
/// </summary>
public static class Operators
{
    /// <summary>Order Crossover: keep a block from p1, fill the rest in p2's relative order.</summary>
    public static GiantTour OrderCrossover(GiantTour p1, GiantTour p2, Rng rng)
    {
        var a = p1.Tasks;
        var b = p2.Tasks;
        int n = a.Count;
        if (n == 0 || b.Count != n) return p1.Clone();

        int c1 = rng.Next(n), c2 = rng.Next(n);
        if (c1 > c2) (c1, c2) = (c2, c1);

        var child = new OrientedTask[n];
        var inBlock = new HashSet<int>();
        for (int k = c1; k <= c2; k++)
        {
            child[k] = a[k];
            inBlock.Add(a[k].StreetId);
        }

        int idx = (c2 + 1) % n;
        for (int offset = 0; offset < n; offset++)
        {
            OrientedTask task = b[(c2 + 1 + offset) % n];
            if (inBlock.Contains(task.StreetId)) continue;
            child[idx] = task;
            idx = (idx + 1) % n;
        }
        return new GiantTour(child.ToList());
    }

    public static GiantTour Mutate(GiantTour tour, TaskCatalog catalog, Rng rng)
    {
        return rng.Next(4) switch
        {
            0 => Swap(tour, rng),
            1 => Relocate(tour, rng),
            2 => ReverseSegment(tour, catalog, rng),
            _ => FlipOrientation(tour, catalog, rng),
        };
    }

    public static GiantTour Swap(GiantTour tour, Rng rng)
    {
        var t = tour.Clone();
        int n = t.Count;
        if (n < 2) return t;
        int i = rng.Next(n), j = rng.Next(n);
        (t.Tasks[i], t.Tasks[j]) = (t.Tasks[j], t.Tasks[i]);
        return t;
    }

    public static GiantTour Relocate(GiantTour tour, Rng rng)
    {
        var t = tour.Clone();
        int n = t.Count;
        if (n < 2) return t;
        int from = rng.Next(n);
        OrientedTask task = t.Tasks[from];
        t.Tasks.RemoveAt(from);
        int to = rng.Next(t.Tasks.Count + 1);
        t.Tasks.Insert(to, task);
        return t;
    }

    /// <summary>Reverses a segment, flipping two-way orientations to keep a coherent traversal.</summary>
    public static GiantTour ReverseSegment(GiantTour tour, TaskCatalog catalog, Rng rng)
    {
        var t = tour.Clone();
        int n = t.Count;
        if (n < 2) return t;
        int i = rng.Next(n), j = rng.Next(n);
        if (i > j) (i, j) = (j, i);
        while (i < j)
        {
            OrientedTask left = t.Tasks[i], right = t.Tasks[j];
            t.Tasks[i] = catalog.CanReverse(right) ? right.Reversed() : right;
            t.Tasks[j] = catalog.CanReverse(left) ? left.Reversed() : left;
            i++;
            j--;
        }
        if (i == j && catalog.CanReverse(t.Tasks[i]))
            t.Tasks[i] = t.Tasks[i].Reversed();
        return t;
    }

    public static GiantTour FlipOrientation(GiantTour tour, TaskCatalog catalog, Rng rng)
    {
        var t = tour.Clone();
        int n = t.Count;
        if (n == 0) return t;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int i = rng.Next(n);
            if (catalog.CanReverse(t.Tasks[i]))
            {
                t.Tasks[i] = t.Tasks[i].Reversed();
                break;
            }
        }
        return t;
    }
}
