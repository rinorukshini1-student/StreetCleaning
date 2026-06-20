namespace StreetCleaning.Core.Scoring;

/// <summary>
/// The decomposed official score of a solution. All quantities are computed from the
/// raw routes; <see cref="OfficialScore"/> is the value the contest uses (0 if invalid).
/// </summary>
public readonly record struct ScoreBreakdown(
    double CleanedLength,
    double WaterWaste,
    double Coverage,
    double Efficiency,
    double Score,
    int CleanedStreetCount)
{
    /// <summary>
    /// The score actually awarded: the computed <see cref="Score"/> when the solution is
    /// valid, otherwise 0.
    /// </summary>
    public double OfficialScore(bool isValid) => isValid ? Score : 0.0;

    public override string ToString() =>
        $"Score={Score:F6} (Coverage={Coverage:F6}, Efficiency={Efficiency:F6}, " +
        $"CleanedLen={CleanedLength:F1}m, Waste={WaterWaste:F4}L, Streets={CleanedStreetCount})";
}
