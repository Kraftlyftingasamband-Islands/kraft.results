using KRAFT.Results.Web.Client.Features.Athletes.Components.Progression;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Progression;

public sealed class ProgressionScaleTests
{
    private static readonly PlotArea Area = new(Left: 50, Top: 30, Right: 750, Bottom: 250);

    [Fact]
    public void SinglePoint_BracketsTheValueWithAtLeastTwoTicks()
    {
        // Act
        ProgressionScale scale = ProgressionScale.Create(
            [new DateOnly(2024, 6, 1)], [450m], minimumStep: 5m, Area, minimumYearLabelSpacing: 36);

        // Assert
        scale.Ticks.Count.ShouldBeGreaterThanOrEqualTo(2);
        scale.Min.ShouldBeLessThan(450m);
        scale.Max.ShouldBeGreaterThan(450m);
        scale.X(new DateOnly(2024, 6, 1)).ShouldBeInRange(Area.Left, Area.Right);
        scale.Y(450m).ShouldBeInRange(Area.Top, Area.Bottom);
    }

    [Fact]
    public void FlatSeries_StillYieldsAtLeastTwoTicksAndPlotsInsideTheArea()
    {
        // Act
        ProgressionScale scale = ProgressionScale.Create(
            [new DateOnly(2023, 3, 1), new DateOnly(2024, 3, 1), new DateOnly(2025, 3, 1)],
            [400m, 400m, 400m],
            minimumStep: 5m,
            Area,
            minimumYearLabelSpacing: 36);

        // Assert
        scale.Ticks.Count.ShouldBeGreaterThanOrEqualTo(2);
        scale.Y(400m).ShouldBeGreaterThan(Area.Top);
        scale.Y(400m).ShouldBeLessThan(Area.Bottom);
    }

    [Theory]
    [InlineData(392.5, 452.5, 5, 20)]
    [InlineData(400, 420, 5, 5)]
    [InlineData(400, 445, 5, 10)]
    [InlineData(300, 900, 5, 200)]
    [InlineData(80, 84, 1, 1)]
    [InlineData(66.59, 90.01, 1, 5)]
    [InlineData(70, 80, 1, 2)]
    public void Step_IsTheSmallestNiceStepGivingAtMostFiveIntervalsOverTheSpan(
        double low, double high, double minimumStep, double expected)
    {
        // Act
        ProgressionScale scale = ProgressionScale.Create(
            [new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1)],
            [(decimal)low, (decimal)high],
            (decimal)minimumStep,
            Area,
            minimumYearLabelSpacing: 36);

        // Assert
        scale.Step.ShouldBe((decimal)expected);
    }

    [Fact]
    public void Range_IsPaddedAndRoundedOutwardToWholeSteps()
    {
        // Act
        ProgressionScale scale = ProgressionScale.Create(
            [new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1)],
            [392.5m, 452.5m],
            minimumStep: 5m,
            Area,
            minimumYearLabelSpacing: 36);

        // Assert
        scale.Min.ShouldBe(380m);
        scale.Max.ShouldBe(480m);
        scale.Ticks.ShouldBe([380m, 400m, 420m, 440m, 460m, 480m]);
        scale.Y(380m).ShouldBe(Area.Bottom);
        scale.Y(480m).ShouldBe(Area.Top);
    }

    [Fact]
    public void Range_DoesNotGoBelowZeroForNonNegativeValues()
    {
        // Act
        ProgressionScale scale = ProgressionScale.Create(
            [new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1)],
            [1m, 12m],
            minimumStep: 5m,
            Area,
            minimumYearLabelSpacing: 36);

        // Assert
        scale.Min.ShouldBe(0m);
    }

    [Fact]
    public void XAxis_SpansWholeYearsFromTheFirstToTheLastDate()
    {
        // Act
        ProgressionScale scale = ProgressionScale.Create(
            [new DateOnly(2019, 2, 23), new DateOnly(2026, 10, 17)],
            [325m, 452.5m],
            minimumStep: 5m,
            Area,
            minimumYearLabelSpacing: 36);

        // Assert
        scale.YearTicks.Select(t => t.Year).ShouldBe([2019, 2020, 2021, 2022, 2023, 2024, 2025, 2026]);
        scale.YearTicks[0].X.ShouldBe(Area.Left);
        scale.X(new DateOnly(2027, 1, 1)).ShouldBe(Area.Right);
        scale.YearTicks.ShouldAllBe(t => t.HasLabel);
        scale.YearTicks[0].LabelX.ShouldBe((scale.YearTicks[0].X + scale.YearTicks[1].X) / 2, tolerance: 0.001);
    }

    [Fact]
    public void YearLabels_AreThinnedWhenYearsAreNarrowerThanTheLabelSpacing()
    {
        // Arrange
        PlotArea narrow = new(Left: 40, Top: 30, Right: 330, Bottom: 230);

        // Act
        ProgressionScale scale = ProgressionScale.Create(
            [new DateOnly(2010, 5, 1), new DateOnly(2025, 5, 1)],
            [300m, 500m],
            minimumStep: 5m,
            narrow,
            minimumYearLabelSpacing: 36);

        // Assert
        scale.YearTicks.Count.ShouldBe(16);
        scale.YearTicks.Where(t => t.HasLabel).Select(t => t.Year).ShouldBe([2010, 2012, 2014, 2016, 2018, 2020, 2022, 2024]);
    }

    [Fact]
    public void Create_RejectsAnEmptySeries()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() =>
            ProgressionScale.Create([], [], minimumStep: 5m, Area, minimumYearLabelSpacing: 36));
    }
}
