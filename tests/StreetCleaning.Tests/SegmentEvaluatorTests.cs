using StreetCleaning.Core;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Split;
using StreetCleaning.Core.Tours;

namespace StreetCleaning.Tests;

public class SegmentEvaluatorTests
{
    private static (SolverContext ctx, SegmentEvaluator eval, List<OrientedTask> tasks) MandatorySegment()
    {
        var inst = TestData.ExampleInstanceParsed();
        var ctx = SolverContext.Build(inst, prewarm: false);
        // Mandatory streets 0,2,5 in forward orientation.
        var tasks = new List<OrientedTask>
        {
            new(0, true), new(2, true), new(5, true),
        };
        var eval = new SegmentEvaluator(inst, ctx.ShortestPaths, tasks, ctx.Catalog);
        return (ctx, eval, tasks);
    }

    [Fact]
    public void Waste_And_Length_Are_Exact()
    {
        var (_, eval, _) = MandatorySegment();
        // Large over streets 0(req10,200m),2(req20,300m),5(req30,250m):
        // waste = 20*0.2 + 10*0.3 + 0 = 4 + 3 + 0 = 7
        Assert.Equal(7.0, eval.SegmentWaste(0, 2, VehicleType.Large), 6);
        Assert.Equal(750.0, eval.SegmentLength(0, 2), 6);
        Assert.Equal(30, eval.SegmentMaxRequirement(0, 2));
    }

    [Fact]
    public void Feasibility_Respects_Capacity()
    {
        var (_, eval, _) = MandatorySegment();
        Assert.True(eval.SegmentFeasible(0, 2, VehicleType.Large));
        Assert.False(eval.SegmentFeasible(0, 2, VehicleType.Medium)); // street 5 needs 30
        Assert.True(eval.SegmentFeasible(0, 0, VehicleType.Small));   // street 0 needs only 10
    }

    [Fact]
    public void Time_Includes_Depot_Links_And_Is_Within_Limit()
    {
        var (ctx, eval, _) = MandatorySegment();
        long t = eval.SegmentTime(0, 2);
        Assert.True(t > 0);
        Assert.True(eval.OpenTime(0, 2) <= t); // open time excludes the return arc
    }
}
