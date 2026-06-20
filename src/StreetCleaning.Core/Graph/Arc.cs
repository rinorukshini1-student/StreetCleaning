namespace StreetCleaning.Core.Graph;

/// <summary>
/// A directed traversal arc. A two-way street yields two arcs (A→B and B→A) that
/// both carry the same <see cref="StreetId"/>; a one-way street yields a single arc.
/// </summary>
public readonly struct Arc
{
    public Arc(int from, int to, int streetId, int time)
    {
        From = from;
        To = to;
        StreetId = streetId;
        Time = time;
    }

    public int From { get; }

    public int To { get; }

    /// <summary>The street this arc belongs to (shared by both arcs of a two-way street).</summary>
    public int StreetId { get; }

    /// <summary>Traversal time in seconds.</summary>
    public int Time { get; }
}
