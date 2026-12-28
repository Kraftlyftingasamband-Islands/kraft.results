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

    [Fact]
    public void MeasuresTheDrawing_FromSleevesDiscsAndGaps()
    {
        // Act
        double width = DiscPlan.Width(DiscPlan.ForSide(400m));

        // Assert
        // 7 × 25 kg (1.15), 10 kg and 2.5 kg (0.7 each), sleeves 0.8 and 1.9, and 10 gaps of 0.18.
        width.ShouldBe(13.95, 0.0001);
    }

    [Fact]
    public void MeasuresTheEmptyBar_AsItsSleevesAndOneGap()
    {
        // Act
        double width = DiscPlan.Width(DiscPlan.ForSide(25m));

        // Assert
        width.ShouldBe(2.88, 0.0001);
    }
}
