using StreetCleaning.Core.IO;
using StreetCleaning.Core.Model;

namespace StreetCleaning.Tests;

public class ParserTests
{
    [Fact]
    public void Parses_Header_Fields()
    {
        var inst = TestData.ExampleInstanceParsed();
        Assert.Equal(6, inst.NodeCount);
        Assert.Equal(10, inst.StreetCount);
        Assert.Equal(300, inst.TimeLimit);
        Assert.Equal(3, inst.VehicleCount);
        Assert.Equal(0, inst.Depot);
        Assert.Equal(0.5, inst.Alpha, 12);
    }

    [Fact]
    public void Parses_Fleet_Types()
    {
        var inst = TestData.ExampleInstanceParsed();
        Assert.Equal(new[] { VehicleType.Small, VehicleType.Medium, VehicleType.Large }, inst.Fleet);
    }

    [Fact]
    public void Classifies_Streets()
    {
        var inst = TestData.ExampleInstanceParsed();
        Assert.Equal(3, inst.MandatoryStreetIds.Length);
        Assert.Equal(4, inst.OptionalStreetIds.Length);
        Assert.False(inst.Streets[3].IsCleanable); // connector
        Assert.Equal(0, inst.Streets[3].Requirement);
    }

    [Fact]
    public void Computes_Normalizers()
    {
        var inst = TestData.ExampleInstanceParsed();
        Assert.Equal(1750.0, inst.LMax, 6);
        Assert.Equal(15.5, inst.WMax, 6);
    }

    [Fact]
    public void OneWay_Street_Is_Directional()
    {
        var inst = TestData.ExampleInstanceParsed();
        Street s3 = inst.Streets[3]; // 0 -> 3 one-way connector
        Assert.False(s3.TwoWay);
        Assert.True(s3.AllowsTraversal(0, 3));
        Assert.False(s3.AllowsTraversal(3, 0));
    }

    [Fact]
    public void Roundtrip_Write_Then_Parse_Is_Stable()
    {
        var inst = TestData.ExampleInstanceParsed();
        string text = InstanceWriter.ToText(inst);
        var reparsed = InstanceParser.ParseText(text, "rt");
        Assert.Equal(inst.NodeCount, reparsed.NodeCount);
        Assert.Equal(inst.StreetCount, reparsed.StreetCount);
        Assert.Equal(inst.LMax, reparsed.LMax, 6);
        Assert.Equal(inst.WMax, reparsed.WMax, 6);
        Assert.Equal(inst.Fleet, reparsed.Fleet);
    }

    [Fact]
    public void Rejects_Invalid_Category()
    {
        const string bad = "2 1 100 1 0 0.5\n0 0\n1 1\n0 1 2 10 100 X 10\nS\n";
        Assert.Throws<FormatException>(() => InstanceParser.ParseText(bad));
    }

    [Fact]
    public void AutoDetects_Optional_Coordinate_Section()
    {
        // Same instance as the no-coordinate example, but WITH the documented coordinate block.
        const string withCoords =
            "6 10 300 3 0 0.5\n" +
            "0.0 0.0\n1.0 0.0\n2.0 0.0\n1.0 1.0\n2.0 1.0\n1.5 2.0\n" +
            "0 1 2 30 200 M 10\n1 3 2 25 150 O 10\n1 2 2 35 300 M 20\n0 3 1 20 0 C 0\n" +
            "3 5 2 15 100 O 10\n2 4 2 30 250 M 30\n3 4 2 40 350 O 20\n4 5 2 20 0 C 0\n" +
            "5 2 2 45 400 O 30\n5 0 2 25 0 C 0\nS M L\n";

        var withC = InstanceParser.ParseText(withCoords);
        var withoutC = TestData.ExampleInstanceParsed();

        Assert.Equal(withoutC.StreetCount, withC.StreetCount);
        Assert.Equal(withoutC.LMax, withC.LMax, 6);
        Assert.Equal(2.0, withC.Junctions[2].X, 9); // coordinates actually parsed
        Assert.Equal(0.0, withoutC.Junctions[2].X, 9); // synthesized origin when absent
    }
}
