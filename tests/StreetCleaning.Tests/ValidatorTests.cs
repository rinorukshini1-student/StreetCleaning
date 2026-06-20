using StreetCleaning.Core.Model;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class ValidatorTests
{
    [Fact]
    public void Example_Solution_Is_Valid_With_Expected_Score()
    {
        var inst = TestData.ExampleInstanceParsed();
        var sol = TestData.ExampleSolutionParsed();
        var report = new Validator(inst).Validate(sol);

        Assert.True(report.IsValid, report.Format());
        Assert.Equal(0.9, report.OfficialScore, 6);
        Assert.Equal(1750.0, report.LMax, 6);
        Assert.Equal(15.5, report.WMax, 6);
    }

    [Fact]
    public void Detects_Missing_Mandatory()
    {
        var inst = TestData.ExampleInstanceParsed();
        var routes = new[]
        {
            VehicleRoute.Empty(0, VehicleType.Small, inst.Depot),
            VehicleRoute.Empty(1, VehicleType.Medium, inst.Depot),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(inst).Validate(new Solution(inst, routes));

        Assert.False(report.IsValid);
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.MandatoryNotCleaned);
        Assert.Equal(0.0, report.OfficialScore, 12);
    }

    [Fact]
    public void Detects_Capacity_Violation()
    {
        var inst = TestData.ExampleInstanceParsed();
        // Small vehicle tries to clean street 2 (req 20).
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Small, new List<int> { 0, 1, 2, 1, 0 }, new List<int> { 0, 2 }),
            VehicleRoute.Empty(1, VehicleType.Medium, inst.Depot),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(inst).Validate(new Solution(inst, routes));
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.CapacityViolation && e.StreetId == 2);
    }

    [Fact]
    public void Detects_Direction_Violation()
    {
        var inst = TestData.ExampleInstanceParsed();
        // Traverse the one-way street 3 (0->3) in reverse: 3->0.
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 3, 0 }, new List<int>()),
            VehicleRoute.Empty(1, VehicleType.Large, inst.Depot),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(inst).Validate(new Solution(inst, routes));
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.DirectionViolation);
    }

    [Fact]
    public void Detects_NonExisting_Connection()
    {
        var inst = TestData.ExampleInstanceParsed();
        // No street between 0 and 4.
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 4, 0 }, new List<int>()),
            VehicleRoute.Empty(1, VehicleType.Large, inst.Depot),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(inst).Validate(new Solution(inst, routes));
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.NonExistingConnection);
    }

    [Fact]
    public void Detects_Cleaned_Without_Traversal()
    {
        var inst = TestData.ExampleInstanceParsed();
        // Claims to clean street 5 but never traverses it.
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 1, 0 }, new List<int> { 5 }),
            VehicleRoute.Empty(1, VehicleType.Large, inst.Depot),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(inst).Validate(new Solution(inst, routes));
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.CleanedWithoutTraversal && e.StreetId == 5);
    }

    [Fact]
    public void Detects_Duplicate_Cleaning()
    {
        var inst = TestData.ExampleInstanceParsed();
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 1, 0 }, new List<int> { 0 }),
            new VehicleRoute(1, VehicleType.Large, new List<int> { 0, 1, 0 }, new List<int> { 0 }),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(inst).Validate(new Solution(inst, routes));
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.DuplicateCleaning && e.StreetId == 0);
    }

    [Fact]
    public void Detects_Time_Limit_Exceeded()
    {
        // Tiny time limit so any movement exceeds it.
        var inst = TestData.ExampleInstanceParsed();
        var smallT = new Instance(inst.NodeCount, 10, inst.Depot, inst.Alpha, inst.Junctions, inst.Streets, inst.Fleet);
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 1, 2, 4, 5, 0 }, new List<int> { 0, 2, 5 }),
            VehicleRoute.Empty(1, VehicleType.Large, inst.Depot),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(smallT).Validate(new Solution(smallT, routes));
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.TimeLimitExceeded);
    }

    [Fact]
    public void Detects_Does_Not_Return_To_Depot()
    {
        var inst = TestData.ExampleInstanceParsed();
        var routes = new[]
        {
            new VehicleRoute(0, VehicleType.Large, new List<int> { 0, 1 }, new List<int> { 0 }),
            VehicleRoute.Empty(1, VehicleType.Large, inst.Depot),
            VehicleRoute.Empty(2, VehicleType.Large, inst.Depot),
        };
        var report = new Validator(inst).Validate(new Solution(inst, routes));
        Assert.Contains(report.Errors, e => e.Code == ValidationErrorCode.DoesNotEndAtDepot);
    }
}
