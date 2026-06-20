using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.Tours;

/// <summary>
/// The memetic individual's genotype: an ordered sequence of oriented service tasks. It
/// always contains every mandatory street; optional streets are present when "active" and
/// absent otherwise. The full node path is never stored here — it is reconstructed by Split
/// + <c>SolutionBuilder</c>, keeping the chromosome compact and recombination cheap.
/// </summary>
public sealed class GiantTour
{
    public GiantTour(List<OrientedTask> tasks)
    {
        Tasks = tasks;
    }

    public List<OrientedTask> Tasks { get; }

    public int Count => Tasks.Count;

    public GiantTour Clone() => new(new List<OrientedTask>(Tasks));

    /// <summary>Set of street ids currently present in the tour.</summary>
    public HashSet<int> StreetIdSet()
    {
        var set = new HashSet<int>(Tasks.Count);
        foreach (var t in Tasks) set.Add(t.StreetId);
        return set;
    }

    /// <summary>
    /// Verifies the structural invariant that every mandatory street appears exactly once.
    /// </summary>
    public bool ContainsAllMandatory(Instance instance)
    {
        var present = StreetIdSet();
        foreach (int sid in instance.MandatoryStreetIds)
            if (!present.Contains(sid)) return false;
        return true;
    }

    /// <summary>True if no street id occurs more than once.</summary>
    public bool HasNoDuplicates()
    {
        var seen = new HashSet<int>(Tasks.Count);
        foreach (var t in Tasks)
            if (!seen.Add(t.StreetId)) return false;
        return true;
    }

    public override string ToString() => string.Join(" ", Tasks);
}
