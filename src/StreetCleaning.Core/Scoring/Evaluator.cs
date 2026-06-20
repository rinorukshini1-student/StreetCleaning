using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.Scoring;

/// <summary>
/// Computes the official objective from a solution's declared cleaned streets:
/// <code>Score = α·Coverage + (1−α)·Efficiency</code>
/// Coverage counts each cleaned street's length once; water waste accrues per cleaning
/// act (so redundant cleaning is penalized through efficiency, never rewarded twice).
/// This class computes metrics only; <see cref="Validation.Validator"/> decides validity.
/// </summary>
public static class Evaluator
{
    public static ScoreBreakdown Evaluate(Solution solution)
    {
        Instance instance = solution.Instance;
        var counted = new bool[instance.StreetCount];
        double cleanedLength = 0;
        double waterWaste = 0;
        int cleanedStreets = 0;

        foreach (var route in solution.Routes)
        {
            int capacity = route.Type.Capacity();
            foreach (int sid in route.CleanedStreetIds)
            {
                if ((uint)sid >= (uint)instance.StreetCount) continue;
                Street street = instance.Streets[sid];
                if (!street.IsCleanable) continue;

                // Waste is charged for every cleaning act, even duplicates.
                waterWaste += street.WaterWaste(capacity);

                // Length contributes only the first time a street is counted.
                if (!counted[sid])
                {
                    counted[sid] = true;
                    cleanedLength += street.Length;
                    cleanedStreets++;
                }
            }
        }

        return FromTotals(instance, cleanedLength, waterWaste, cleanedStreets);
    }

    /// <summary>Builds a breakdown directly from aggregate totals (used by exact models).</summary>
    public static ScoreBreakdown FromTotals(Instance instance, double cleanedLength, double waterWaste, int cleanedStreetCount)
    {
        double coverage = instance.LMax > 0 ? cleanedLength / instance.LMax : 1.0;
        double efficiency = instance.WMax > 0 ? 1.0 - waterWaste / instance.WMax : 1.0;
        double score = instance.Alpha * coverage + (1.0 - instance.Alpha) * efficiency;
        return new ScoreBreakdown(cleanedLength, waterWaste, coverage, efficiency, score, cleanedStreetCount);
    }
}
