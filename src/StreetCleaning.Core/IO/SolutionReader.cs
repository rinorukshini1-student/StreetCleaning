using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.IO;

/// <summary>
/// Reads a submission file back into a <see cref="Solution"/>. Used by tests and by the
/// independent validation workflow (parse → validate) so that solver and checker share no
/// in-memory state.
/// </summary>
public static class SolutionReader
{
    public static Solution ParseFile(string path, Instance instance)
    {
        using var reader = new StreamReader(path);
        return Parse(reader, instance);
    }

    public static Solution ParseText(string text, Instance instance)
    {
        using var reader = new StringReader(text);
        return Parse(reader, instance);
    }

    public static Solution Parse(TextReader textReader, Instance instance)
    {
        // The cleaned-streets line can legitimately be empty, so this format is strictly
        // line-positional: count, then (n, nodes, cleaned) per vehicle. We read all lines
        // and index them directly, skipping only leading blank lines before the count.
        var lines = new List<string>();
        string? line;
        while ((line = textReader.ReadLine()) is not null)
            lines.Add(line);

        int idx = 0;
        while (idx < lines.Count && lines[idx].Trim().Length == 0) idx++; // skip leading blanks

        if (idx >= lines.Count) throw new FormatException("Empty submission file.");
        int c = int.Parse(lines[idx++].Trim());

        var routes = new VehicleRoute[c];
        for (int v = 0; v < c; v++)
        {
            if (idx >= lines.Count) throw new FormatException($"Vehicle {v}: missing node-count line.");
            // The declared count is informational only: the official example is valid yet its
            // declared counts are off by one versus the explicit node lists, and the route must
            // return to the depot. The node line is therefore treated as authoritative.
            _ = int.Parse(lines[idx++].Trim());

            if (idx >= lines.Count) throw new FormatException($"Vehicle {v}: missing node list.");
            var nodes = ParseInts(lines[idx++]);

            // The cleaned line always exists per the format (possibly empty). If the file
            // ends early on the last vehicle, treat the cleaned set as empty.
            var cleaned = idx < lines.Count ? ParseInts(lines[idx++]) : new List<int>();

            VehicleType type = v < instance.Fleet.Length ? instance.Fleet[v] : VehicleType.Large;
            routes[v] = new VehicleRoute(v, type, nodes, cleaned);
        }

        return new Solution(instance, routes);
    }

    private static List<int> ParseInts(string s)
    {
        var result = new List<int>();
        foreach (var tok in s.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            result.Add(int.Parse(tok));
        return result;
    }
}
