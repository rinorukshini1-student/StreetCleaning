using System.Text;
using StreetCleaning.Core.Scoring;

namespace StreetCleaning.Core.Validation;

/// <summary>The complete result of validating a solution.</summary>
public sealed class ValidationReport
{
    private readonly List<ValidationError> _errors = new();

    public IReadOnlyList<ValidationError> Errors => _errors;

    public bool IsValid => _errors.Count == 0;

    /// <summary>Recomputed score metrics (independent of the solver).</summary>
    public ScoreBreakdown Score { get; internal set; }

    /// <summary>Per-vehicle route durations in seconds.</summary>
    public long[] RouteTimes { get; internal set; } = Array.Empty<long>();

    /// <summary>Independently recomputed coverage normalizer.</summary>
    public double LMax { get; internal set; }

    /// <summary>Independently recomputed worst-case water waste normalizer.</summary>
    public double WMax { get; internal set; }

    /// <summary>The official score awarded (0 when invalid).</summary>
    public double OfficialScore => Score.OfficialScore(IsValid);

    internal void Add(ValidationError error) => _errors.Add(error);

    public string Format()
    {
        var sb = new StringBuilder();
        sb.AppendLine(IsValid ? "VALID" : $"INVALID ({_errors.Count} error(s))");
        sb.AppendLine($"  OfficialScore = {OfficialScore:F6}");
        sb.AppendLine($"  {Score}");
        sb.AppendLine($"  LMax={LMax:F1}  WMax={WMax:F4}");
        foreach (var e in _errors)
            sb.AppendLine($"  - {e}");
        return sb.ToString();
    }
}
