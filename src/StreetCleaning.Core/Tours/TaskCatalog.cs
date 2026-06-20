using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.Tours;

/// <summary>
/// Per-instance precomputed lookup tables for the cleanable streets (the "tasks"). Resolving
/// task geometry (entry/exit nodes, requirement, length) through flat arrays keeps the hot
/// loops of construction, Split and local search allocation-free and cache-friendly.
/// </summary>
public sealed class TaskCatalog
{
    private readonly Instance _instance;

    public TaskCatalog(Instance instance)
    {
        _instance = instance;
        var mandatory = new List<OrientedTask>();
        var optional = new List<OrientedTask>();
        foreach (var s in instance.Streets)
        {
            if (s.Category == StreetCategory.Mandatory)
                mandatory.Add(new OrientedTask(s.Id, true));
            else if (s.Category == StreetCategory.Optional)
                optional.Add(new OrientedTask(s.Id, true));
        }

        MandatoryTasks = mandatory.ToArray();
        OptionalTasks = optional.ToArray();
        CleanableStreetIds = MandatoryTasks.Concat(OptionalTasks).Select(t => t.StreetId).ToArray();
    }

    /// <summary>Default-oriented (forward) mandatory tasks.</summary>
    public OrientedTask[] MandatoryTasks { get; }

    /// <summary>Default-oriented (forward) optional tasks.</summary>
    public OrientedTask[] OptionalTasks { get; }

    public int[] CleanableStreetIds { get; }

    public int CleanableCount => CleanableStreetIds.Length;

    /// <summary>Junction at which a vehicle starts traversing the task.</summary>
    public int Entry(in OrientedTask task)
    {
        Street s = _instance.Streets[task.StreetId];
        return task.Forward ? s.A : s.B;
    }

    /// <summary>Junction at which the vehicle finishes traversing the task.</summary>
    public int Exit(in OrientedTask task)
    {
        Street s = _instance.Streets[task.StreetId];
        return task.Forward ? s.B : s.A;
    }

    public int Requirement(in OrientedTask task) => _instance.Streets[task.StreetId].Requirement;

    public int Length(in OrientedTask task) => _instance.Streets[task.StreetId].Length;

    public double LengthKm(in OrientedTask task) => _instance.Streets[task.StreetId].LengthKm;

    public int TraversalTime(in OrientedTask task) => _instance.Streets[task.StreetId].TraversalTime;

    /// <summary>True if the task's street may be oriented backward (i.e. is two-way).</summary>
    public bool CanReverse(in OrientedTask task) => _instance.Streets[task.StreetId].TwoWay;

    public bool CanReverse(int streetId) => _instance.Streets[streetId].TwoWay;

    public bool IsMandatory(int streetId) => _instance.Streets[streetId].Category == StreetCategory.Mandatory;

    /// <summary>Returns the legal orientation closest to forward for a given street id.</summary>
    public OrientedTask DefaultTask(int streetId) => new(streetId, true);
}
