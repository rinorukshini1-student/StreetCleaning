using StreetCleaning.Core.Graph;
using StreetCleaning.Core.IO;
using StreetCleaning.Core.ShortestPaths;

namespace StreetCleaning.Tests;

public class GeneratorTests
{
    [Fact]
    public void Generated_Instance_Is_Parseable_And_Connected()
    {
        var inst = InstanceGenerator.Generate(new GeneratorOptions
        {
            Nodes = 80,
            Streets = 200,
            Vehicles = 5,
            Seed = 42,
        });

        string text = InstanceWriter.ToText(inst);
        var reparsed = InstanceParser.ParseText(text, inst.Name);
        Assert.Equal(inst.StreetCount, reparsed.StreetCount);

        var graph = RoadGraph.Build(reparsed);
        var sp = DijkstraEngine.SingleSource(graph, reparsed.Depot);
        foreach (long d in sp.Distance)
            Assert.NotEqual(ShortestPathResult.Unreachable, d);
    }

    [Fact]
    public void Generation_Is_Deterministic_For_Seed()
    {
        var a = InstanceGenerator.Generate(new GeneratorOptions { Seed = 7, Nodes = 30, Streets = 60 });
        var b = InstanceGenerator.Generate(new GeneratorOptions { Seed = 7, Nodes = 30, Streets = 60 });
        Assert.Equal(InstanceWriter.ToText(a), InstanceWriter.ToText(b));
    }

    [Fact]
    public void Fleet_Contains_Large_So_All_Streets_Cleanable()
    {
        var inst = InstanceGenerator.Generate(new GeneratorOptions { Seed = 3 });
        Assert.True(inst.LargeCount >= 1);
    }
}
