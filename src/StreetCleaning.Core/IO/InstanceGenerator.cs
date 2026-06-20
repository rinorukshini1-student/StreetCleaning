using StreetCleaning.Core.Infrastructure;
using StreetCleaning.Core.Model;

namespace StreetCleaning.Core.IO;

public sealed class GeneratorOptions
{
    public int Nodes { get; set; } = 50;
    public int Streets { get; set; } = 120;
    public int Vehicles { get; set; } = 4;
    public int TimeLimit { get; set; } = 100_000;
    public double Alpha { get; set; } = 0.5;
    public int Seed { get; set; } = 1;

    /// <summary>Approximate fraction of cleanable streets that are mandatory.</summary>
    public double MandatoryFraction { get; set; } = 0.35;

    /// <summary>Approximate fraction of streets that are connectors.</summary>
    public double ConnectorFraction { get; set; } = 0.2;

    /// <summary>Fraction of streets that are one-way.</summary>
    public double OneWayFraction { get; set; } = 0.25;
}

/// <summary>
/// Generates random but well-formed, connected instances for testing and benchmarking.
/// A two-way spanning tree guarantees the depot can reach and return from every junction,
/// and the fleet always contains a Large vehicle so every requirement level is cleanable.
/// </summary>
public static class InstanceGenerator
{
    public static Instance Generate(GeneratorOptions options)
    {
        int n = Math.Max(2, options.Nodes);
        int m = Math.Max(n - 1, options.Streets);
        var rng = new Rng(options.Seed);

        var junctions = new Junction[n];
        for (int i = 0; i < n; i++)
            junctions[i] = new Junction(rng.NextDouble() * 1000.0, rng.NextDouble() * 1000.0);

        var usedPairs = new HashSet<long>();
        var streetList = new List<Street>(m);
        int nextId = 0;

        // Spanning tree (two-way) for guaranteed strong connectivity.
        var order = Enumerable.Range(0, n).ToList();
        rng.Shuffle(order);
        for (int i = 1; i < n; i++)
        {
            int a = order[i];
            int b = order[rng.Next(i)];
            AddStreet(a, b, twoWay: true);
        }

        // Extra edges up to M.
        int safety = 0;
        while (streetList.Count < m && safety < m * 20)
        {
            safety++;
            int a = rng.Next(n);
            int b = rng.Next(n);
            if (a == b) continue;
            bool twoWay = !rng.NextBool(options.OneWayFraction);
            AddStreet(a, b, twoWay);
        }

        var streets = streetList.ToArray();

        // Fleet: at least one Large so every street is cleanable by some vehicle.
        int c = Math.Max(1, options.Vehicles);
        var fleet = new VehicleType[c];
        fleet[0] = VehicleType.Large;
        for (int i = 1; i < c; i++)
            fleet[i] = (VehicleType)(new[] { 10, 20, 30 }[rng.Next(3)]);

        int depot = rng.Next(n);
        return new Instance(n, options.TimeLimit, depot, options.Alpha, junctions, streets, fleet,
            $"gen_n{n}_m{streets.Length}_s{options.Seed}");

        void AddStreet(int a, int b, bool twoWay)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (!usedPairs.Add(key)) return; // at most one street per junction pair

            double roll = rng.NextDouble();
            StreetCategory category;
            if (roll < options.ConnectorFraction) category = StreetCategory.Connector;
            else if (roll < options.ConnectorFraction +
                     (1 - options.ConnectorFraction) * options.MandatoryFraction)
                category = StreetCategory.Mandatory;
            else category = StreetCategory.Optional;

            int time = rng.Next(1, 200);
            int length = category == StreetCategory.Connector ? 0 : rng.Next(50, 1000);
            int requirement = category == StreetCategory.Connector
                ? 0
                : new[] { 10, 20, 30 }[rng.Next(3)];

            streetList.Add(new Street(nextId++, a, b, twoWay, time, length, category, requirement));
        }
    }

    public static void GenerateToFile(string path, GeneratorOptions options) =>
        InstanceWriter.WriteFile(path, Generate(options));
}
