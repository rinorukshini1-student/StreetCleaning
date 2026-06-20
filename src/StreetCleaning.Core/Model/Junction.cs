namespace StreetCleaning.Core.Model;

/// <summary>Geographic coordinates of a junction (graph node).</summary>
public readonly struct Junction
{
    public Junction(double x, double y)
    {
        X = x;
        Y = y;
    }

    public double X { get; }

    public double Y { get; }

    /// <summary>Euclidean distance to another junction in coordinate units.</summary>
    public double DistanceTo(in Junction other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public override string ToString() => $"({X}, {Y})";
}
