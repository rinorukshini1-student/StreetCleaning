using StreetCleaning.Core.IO;
using StreetCleaning.Core.Model;
using StreetCleaning.Core.Validation;

namespace StreetCleaning.Tests;

public class IoRoundtripTests
{
    [Fact]
    public void Solution_Write_Then_Read_Preserves_Routes()
    {
        var inst = TestData.ExampleInstanceParsed();
        var original = TestData.ExampleSolutionParsed();

        string text = SolutionWriter.ToText(original);
        var reparsed = SolutionReader.ParseText(text, inst);

        Assert.Equal(original.Routes.Length, reparsed.Routes.Length);
        for (int i = 0; i < original.Routes.Length; i++)
        {
            Assert.Equal(original.Routes[i].NodePath, reparsed.Routes[i].NodePath);
            Assert.Equal(original.Routes[i].CleanedStreetIds, reparsed.Routes[i].CleanedStreetIds);
        }
    }

    [Fact]
    public void Output_Matches_Official_Submission_Node_Count_Convention()
    {
        var inst = TestData.ExampleInstanceParsed();
        var sol = TestData.ExampleSolutionParsed();
        string text = SolutionWriter.ToText(sol);
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        // Vehicle 1 in the README example: n=4, five junctions on the line.
        Assert.Equal("4", lines[1]);
        Assert.Equal("0 1 3 5 0", lines[2]);
        Assert.Equal(4, SolutionWriter.OfficialDeclaredNodeCount(sol.Routes[0].NodePath, inst.Depot));
        Assert.Equal(5, SolutionWriter.CountNodesOnLine(lines[2]));
        Assert.Equal(SolutionWriter.CountNodesOnLine(lines[2]),
            SolutionWriter.OfficialDeclaredNodeCount(sol.Routes[0].NodePath, inst.Depot) + 1);
    }

    [Fact]
    public void Idle_Vehicle_Declares_Single_Node_Route()
    {
        var inst = TestData.ExampleInstanceParsed();
        var sol = Solution.Idle(inst);
        string text = SolutionWriter.ToText(sol);
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("1", lines[1]);
        Assert.Equal(inst.Depot.ToString(), lines[2]);
    }

    [Fact]
    public void Output_Uses_Unix_Line_Endings()
    {
        var text = SolutionWriter.ToText(TestData.ExampleSolutionParsed());
        Assert.DoesNotContain("\r\n", text);
        Assert.StartsWith("3\n", text);
    }

    [Fact]
    public void Idle_Vehicle_Has_Empty_Cleaned_Line()
    {
        var inst = TestData.ExampleInstanceParsed();
        var sol = Solution.Idle(inst);
        string text = SolutionWriter.ToText(sol);
        var reparsed = SolutionReader.ParseText(text, inst);
        Assert.All(reparsed.Routes, r => Assert.Empty(r.CleanedStreetIds));
    }

    [Fact]
    public void WriteValidatedFile_Refuses_Infeasible_Solution()
    {
        var inst = TestData.ExampleInstanceParsed();
        var infeasible = Solution.Idle(inst); // misses mandatory streets
        string tmp = Path.GetTempFileName();
        try
        {
            var report = SolutionWriter.WriteValidatedFile(tmp, infeasible, new Validator(inst));
            Assert.False(report.IsValid);
            Assert.Equal(0, new FileInfo(tmp).Length); // nothing written
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Fact]
    public void WriteValidatedFile_Writes_Feasible_Solution()
    {
        var inst = TestData.ExampleInstanceParsed();
        var sol = TestData.ExampleSolutionParsed();
        string tmp = Path.GetTempFileName();
        try
        {
            var report = SolutionWriter.WriteValidatedFile(tmp, sol, new Validator(inst));
            Assert.True(report.IsValid);
            Assert.True(new FileInfo(tmp).Length > 0);
            // Re-read and re-validate (independent checker round-trip).
            var reread = SolutionReader.ParseFile(tmp, inst);
            Assert.True(new Validator(inst).Validate(reread).IsValid);
        }
        finally
        {
            File.Delete(tmp);
        }
    }
}
