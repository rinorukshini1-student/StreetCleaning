using StreetCleaning.Core.Model;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.Split;

/// <summary>One route produced by Split: a contiguous block of tasks assigned a vehicle type.</summary>
public sealed class SplitRoute
{
    public SplitRoute(VehicleType type, List<OrientedTask> tasks, long time, double length, double waste)
    {
        Type = type;
        Tasks = tasks;
        Time = time;
        Length = length;
        Waste = waste;
    }

    public VehicleType Type { get; }

    public List<OrientedTask> Tasks { get; }

    public long Time { get; }

    public double Length { get; }

    public double Waste { get; }

    public int CleanedCount => Tasks.Count;
}

/// <summary>The outcome of splitting a Giant Tour into vehicle routes.</summary>
public sealed class SplitResult
{
    public SplitResult(IReadOnlyList<SplitRoute> routes, bool feasible, double value,
        int servedTaskCount, int totalTaskCount)
    {
        Routes = routes;
        Feasible = feasible;
        Value = value;
        ServedTaskCount = servedTaskCount;
        TotalTaskCount = totalTaskCount;
    }

    public IReadOnlyList<SplitRoute> Routes { get; }

    /// <summary>True if all tasks were assigned within the fleet and time limit.</summary>
    public bool Feasible { get; }

    /// <summary>Total objective contribution (coverage minus weighted waste) of all routes.</summary>
    public double Value { get; }

    public int ServedTaskCount { get; }

    public int TotalTaskCount { get; }

    public static SplitResult Infeasible(int totalTasks) =>
        new(Array.Empty<SplitRoute>(), false, double.NegativeInfinity, 0, totalTasks);
}
