using System.Globalization;
using System.Text;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Core.IO;

/// <summary>
/// Writes solutions in the official submission format using UNIX (\n) line endings:
/// <code>
/// C
/// (per vehicle)
///   n
///   n junction indices
///   cleaned street ids (empty line if none)
/// </code>
/// </summary>
public static class SolutionWriter
{
    /// <summary>
    /// Declared route length in the official submission format. Matches the README example:
    /// for a depot-to-depot path with at least two nodes, <c>n = nodePath.Count - 1</c>
    /// because the closing return to the depot is listed but not counted in <c>n</c>.
    /// </summary>
    public static int OfficialDeclaredNodeCount(IReadOnlyList<int> nodePath, int depot)
    {
        if (nodePath.Count == 0) return 0;
        if (nodePath.Count >= 2 && nodePath[0] == depot && nodePath[^1] == depot)
            return nodePath.Count - 1;
        return nodePath.Count;
    }

    /// <summary>Counts integers on the node line of a written route block.</summary>
    public static int CountNodesOnLine(string nodeLine) =>
        nodeLine.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;

    /// <summary>Serializes a solution to a string (no validation).</summary>
    public static string ToText(Solution solution)
    {
        var sb = new StringBuilder();
        int depot = solution.Instance.Depot;
        sb.Append(solution.Routes.Length.ToString(CultureInfo.InvariantCulture)).Append('\n');
        foreach (var route in solution.Routes)
        {
            int n = OfficialDeclaredNodeCount(route.NodePath, depot);
            sb.Append(n.ToString(CultureInfo.InvariantCulture)).Append('\n');
            AppendInts(sb, route.NodePath);
            sb.Append('\n');
            AppendInts(sb, route.CleanedStreetIds);
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// Validates the solution, writes it only if valid, and returns the validation report.
    /// Implements the required "validate → write → (caller re-validates)" safety workflow.
    /// Never writes an infeasible solution.
    /// </summary>
    public static ValidationReport WriteValidatedFile(string path, Solution solution, Validator validator)
    {
        ValidationReport report = validator.Validate(solution);
        if (!report.IsValid)
            return report;

        File.WriteAllText(path, ToText(solution), new UTF8Encoding(false));
        return report;
    }

    public static void WriteFile(string path, Solution solution) =>
        File.WriteAllText(path, ToText(solution), new UTF8Encoding(false));

    private static void AppendInts(StringBuilder sb, List<int> values)
    {
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(values[i].ToString(CultureInfo.InvariantCulture));
        }
    }
}
