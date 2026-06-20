using StreetCleaning.Core.IO;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Scoring;

namespace StreetCleaning.Tests;

public class EvaluatorTests
{
    [Fact]
    public void Example_Submission_Scores_As_In_Readme()
    {
        var sol = TestData.ExampleSolutionParsed();
        var score = Evaluator.Evaluate(sol);

        Assert.Equal(1400.0, score.CleanedLength, 6);
        Assert.Equal(0.0, score.WaterWaste, 6);
        Assert.Equal(0.8, score.Coverage, 6);
        Assert.Equal(1.0, score.Efficiency, 6);
        Assert.Equal(0.9, score.Score, 6);
        Assert.Equal(6, score.CleanedStreetCount);
    }

    [Fact]
    public void Duplicate_Cleaning_Counts_Length_Once_But_Waste_Twice()
    {
        var inst = TestData.ExampleInstanceParsed();
        // Two Large vehicles both clean street 1 (Optional, req 10, len 150).
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 1, 3, 1, 0 }, new List<int> { 1 }),
            new VehicleRoute(1, VehicleType.Large, new List<int> { 0, 1, 3, 1, 0 }, new List<int> { 1 }),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var score = Evaluator.Evaluate(new Solution(inst, routes));

        Assert.Equal(150.0, score.CleanedLength, 6);     // counted once
        Assert.Equal(2 * (30 - 10) * 0.150, score.WaterWaste, 6); // charged twice
    }

    [Fact]
    public void WMax_Zero_Yields_Efficiency_One()
    {
        // All cleanable streets are heavy (req 30): cleaning by Large wastes nothing => WMax = 0.
        const string text =
            "3 3 1000 1 0 0.5\n0 0\n1 0\n2 0\n" +
            "0 1 2 10 100 M 30\n" +
            "1 2 2 10 100 O 30\n" +
            "0 2 2 10 0 C 0\n" +
            "L\n";
        var inst = InstanceParser.ParseText(text);
        Assert.Equal(0.0, inst.WMax, 9);

        var sol = new Solution(inst, new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 1, 2, 0 }, new List<int> { 0, 1 }),
        });
        var score = Evaluator.Evaluate(sol);
        Assert.Equal(1.0, score.Efficiency, 12);
    }
}
