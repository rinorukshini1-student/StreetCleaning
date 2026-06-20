namespace StreetCleaning.Core.Memetic;

/// <summary>
/// Broken-pairs distance between two Giant Tours that share the same street set: the fraction
/// of streets whose immediate successor differs. 0 = identical adjacency, 1 = fully different.
/// Cheap (O(streets)) and a good diversity proxy for order-based recombination.
/// </summary>
public static class TourDistance
{
    public static double BrokenPairs(Individual a, Individual b, int streetCount)
    {
        int[] sa = a.Successor(streetCount);
        int[] sb = b.Successor(streetCount);
        int differing = 0, total = 0;
        for (int sid = 0; sid < streetCount; sid++)
        {
            if (sa[sid] == -1 && sb[sid] == -1) continue; // street absent in both adjacency tables
            total++;
            if (sa[sid] != sb[sid]) differing++;
        }
        return total == 0 ? 0.0 : (double)differing / total;
    }
}
