using KRAFT.Results.Web.Client.Features.Displays;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Displays;

public sealed class DiscPlanTests
{
    [Fact]
    public void SplitsOneSide_LargestFirst_AfterTheBarAndCollars()
    {
        // Act
        IReadOnlyList<Disc> side = DiscPlan.ForSide(262.5m);

        // Assert
        side.Select(d => d.Weight).ShouldBe([25m, 25m, 25m, 25m, 15m, 2.5m, 1.25m]);
    }

    [Fact]
    public void UsesDiscsDownTo0Point25_ForARecordWeight()
    {
        // Act
        IReadOnlyList<Disc> side = DiscPlan.ForSide(100.5m);

        // Assert
        side.Select(d => d.Weight).ShouldBe([25m, 10m, 2.5m, 0.25m]);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(20)]
    public void ShowsTheEmptyBar_ForAWeightOf25OrLess(int weight)
    {
        // Act
        IReadOnlyList<Disc> side = DiscPlan.ForSide(weight);

        // Assert
        side.ShouldBeEmpty();
    }

    [Fact]
    public void ColoursThe25Red_20Blue_And15Yellow()
    {
        // Act
        IReadOnlyList<Disc> side = [.. DiscPlan.ForSide(105m), .. DiscPlan.ForSide(65m)];

        // Assert
        side.Select(d => (d.Weight, d.Color)).ShouldBe([(25m, "#d62828"), (15m, "#f2c430"), (20m, "#1d5fbf")]);
    }
}
