using StreetCleaning.Core.Infrastructure;

namespace StreetCleaning.Tests;

public class InfrastructureTests
{
    [Fact]
    public void Config_Roundtrips_Through_Json()
    {
        var cfg = SolverConfig.Default();
        cfg.PopulationSize = 77;
        cfg.Seed = 999;
        cfg.GlobalTimeLimitSeconds = 12.5;

        string json = cfg.ToJson();
        var loaded = System.Text.Json.JsonSerializer.Deserialize<SolverConfig>(json)!;

        Assert.Equal(77, loaded.PopulationSize);
        Assert.Equal(999, loaded.Seed);
        Assert.Equal(12.5, loaded.GlobalTimeLimitSeconds, 6);
    }

    [Theory]
    [InlineData(30, InstanceSizeClass.Small)]
    [InlineData(1000, InstanceSizeClass.Medium)]
    [InlineData(9000, InstanceSizeClass.Large)]
    public void Classifies_Instance_Size(int streets, InstanceSizeClass expected)
    {
        Assert.Equal(expected, SolverConfig.Default().Classify(streets));
    }

    [Fact]
    public void Rng_Is_Deterministic_For_Seed()
    {
        var a = new Rng(123);
        var b = new Rng(123);
        for (int i = 0; i < 100; i++)
            Assert.Equal(a.Next(1000), b.Next(1000));
    }

    [Fact]
    public void Rng_WeightedPick_Honors_Zero_Weights()
    {
        var rng = new Rng(1);
        var weights = new[] { 0.0, 1.0, 0.0 };
        for (int i = 0; i < 50; i++)
            Assert.Equal(1, rng.WeightedPick(weights));
    }

    [Fact]
    public void TimeBudget_Expires()
    {
        using var budget = TimeBudget.FromSeconds(0.05);
        Assert.False(budget.IsExpired);
        Thread.Sleep(120);
        Assert.True(budget.IsExpired);
        Assert.Throws<OperationCanceledException>(() => budget.ThrowIfExpired());
    }
}
