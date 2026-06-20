namespace StreetCleaning.Core.Tours;

/// <summary>
/// A service task in a Giant Tour: a cleanable street together with the orientation in
/// which the vehicle traverses (and cleans) it. <c>Forward</c> = A→B ('+'),
/// <c>!Forward</c> = B→A ('−'). Backward orientation is only legal for two-way streets.
/// </summary>
public readonly record struct OrientedTask(int StreetId, bool Forward)
{
    public OrientedTask Reversed() => new(StreetId, !Forward);

    public char OrientationSign => Forward ? '+' : '-';

    public override string ToString() => $"({StreetId}{OrientationSign})";
}
