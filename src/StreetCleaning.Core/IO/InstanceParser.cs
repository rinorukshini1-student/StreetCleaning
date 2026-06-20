using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.IO;

/// <summary>
/// Parses problem instances in the official text format:
/// <code>
/// N M T C S alpha
/// [optional: N lines  x y]   &lt;-- present in the README prose, absent in the real datasets
/// (M lines)  A B D Cost Length Cat R
/// (1 line)   C vehicle-type tokens (S/M/L)
/// </code>
/// The coordinate section is auto-detected: street records have a non-numeric category in
/// their 6th field, whereas coordinates are all numeric. When coordinates are absent (as in
/// the actual training instances), junctions default to the origin and coordinate-based
/// heuristics gracefully fall back to graph-distance methods.
/// The parser is independent of the solver and performs strict validation of ranges.
/// </summary>
public static class InstanceParser
{
    public static Instance ParseFile(string path)
    {
        using var stream = new StreamReader(path);
        return Parse(stream, Path.GetFileNameWithoutExtension(path));
    }

    public static Instance ParseText(string text, string name = "instance")
    {
        using var reader = new StringReader(text);
        return Parse(reader, name);
    }

    public static Instance Parse(TextReader textReader, string name = "instance")
    {
        var tr = new TokenReader(textReader);

        int n = tr.NextInt();
        int m = tr.NextInt();
        int t = tr.NextInt();
        int c = tr.NextInt();
        int depot = tr.NextInt();
        double alpha = tr.NextDouble();

        if (n < 1) throw new FormatException($"N must be >= 1 (got {n}).");
        if (m < 1) throw new FormatException($"M must be >= 1 (got {m}).");
        if (c < 1) throw new FormatException($"C must be >= 1 (got {c}).");

        // Detect the optional coordinate section. With coordinates present, the token at
        // offset 5 (the 6th coordinate value) is numeric; without them it is the category
        // letter (M/O/C) of the first street record.
        bool hasCoordinates = !IsCategoryToken(tr.Peek(5));

        var junctions = new Junction[n];
        if (hasCoordinates)
        {
            for (int i = 0; i < n; i++)
            {
                double x = tr.NextDouble();
                double y = tr.NextDouble();
                junctions[i] = new Junction(x, y);
            }
        }
        else
        {
            for (int i = 0; i < n; i++)
                junctions[i] = new Junction(0, 0);
        }

        var streets = new Street[m];
        for (int j = 0; j < m; j++)
        {
            int a = tr.NextInt();
            int b = tr.NextInt();
            int d = tr.NextInt();
            int cost = tr.NextInt();
            int length = tr.NextInt();
            string catToken = tr.Next();
            int requirement = tr.NextInt();

            if (a < 0 || a >= n) throw new FormatException($"Street {j}: junction A {a} out of range.");
            if (b < 0 || b >= n) throw new FormatException($"Street {j}: junction B {b} out of range.");
            if (d != 1 && d != 2) throw new FormatException($"Street {j}: direction must be 1 or 2 (got {d}).");

            var category = StreetCategoryExtensions.Parse(catToken);
            if (category.IsCleanable() && requirement is not (10 or 20 or 30))
                throw new FormatException($"Street {j}: cleaning requirement must be 10, 20 or 30 (got {requirement}).");

            streets[j] = new Street(j, a, b, twoWay: d == 2, cost, length, category, requirement);
        }

        var fleet = new VehicleType[c];
        for (int k = 0; k < c; k++)
        {
            string token = tr.Next();
            if (token.Length != 1)
                throw new FormatException($"Vehicle {k}: expected a single character S/M/L (got '{token}').");
            fleet[k] = VehicleTypeExtensions.Parse(token[0]);
        }

        return new Instance(n, t, depot, alpha, junctions, streets, fleet, name);
    }

    private static bool IsCategoryToken(string? token) =>
        token is "M" or "O" or "C";
}
