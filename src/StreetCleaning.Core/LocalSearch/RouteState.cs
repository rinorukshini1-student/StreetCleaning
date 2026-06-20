using StreetCleaning.Core.Model;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Core.LocalSearch;

/// <summary>A mutable vehicle route used during local search, with cached time/length/waste.</summary>
public sealed class RouteState
{
    public RouteState(VehicleType type, List<OrientedTask> tasks)
    {
        Type = type;
        Tasks = tasks;
    }

    public VehicleType Type { get; }

    public List<OrientedTask> Tasks { get; }

    public long Time { get; private set; }

    public double Length { get; private set; }

    public double Waste { get; private set; }

    public int Capacity => Type.Capacity();

    public void Recompute(RouteGeometry geo)
    {
        Time = geo.RouteTime(Tasks);
        double len = 0, waste = 0;
        foreach (OrientedTask t in Tasks)
        {
            len += geo.Catalog.Length(t);
            waste += (Capacity - geo.Catalog.Requirement(t)) * geo.Catalog.LengthKm(t);
        }
        Length = len;
        Waste = waste;
    }

    public RouteState Clone() => new(Type, new List<OrientedTask>(Tasks))
    {
        Time = Time,
        Length = Length,
        Waste = Waste,
    };
}
