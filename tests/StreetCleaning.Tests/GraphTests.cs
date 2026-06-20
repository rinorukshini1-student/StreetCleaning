using StreetCleaning.Core.Graph;

namespace StreetCleaning.Tests;

public class GraphTests
{
    [Fact]
    public void TwoWay_Streets_Produce_Two_Arcs_With_Same_Id()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);

        // Street 0 is two-way 0<->1.
        Assert.True(graph.TryGetStreet(0, 1, out int s01, out int t01));
        Assert.True(graph.TryGetStreet(1, 0, out int s10, out int t10));
        Assert.Equal(0, s01);
        Assert.Equal(0, s10);
        Assert.Equal(30, t01);
        Assert.Equal(t01, t10);
    }

    [Fact]
    public void OneWay_Reverse_Move_Is_Rejected()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);

        // Street 3 is one-way 0->3.
        Assert.True(graph.TryGetStreet(0, 3, out _, out _));
        Assert.False(graph.TryGetStreet(3, 0, out _, out _));
    }

    [Fact]
    public void Reverse_Graph_Flips_OneWay_Direction()
    {
        var inst = TestData.ExampleInstanceParsed();
        var reverse = RoadGraph.BuildReverse(inst);

        // In the reverse graph the one-way 0->3 becomes traversable 3->0.
        Assert.True(reverse.TryGetStreet(3, 0, out _, out _));
        Assert.False(reverse.TryGetStreet(0, 3, out _, out _));
    }

    [Fact]
    public void Arc_Count_Matches_Expected()
    {
        var inst = TestData.ExampleInstanceParsed();
        var graph = RoadGraph.Build(inst);
        // 9 two-way streets (2 arcs) + 1 one-way street (1 arc) = 19 arcs.
        Assert.Equal(19, graph.ArcCount);
    }
}
