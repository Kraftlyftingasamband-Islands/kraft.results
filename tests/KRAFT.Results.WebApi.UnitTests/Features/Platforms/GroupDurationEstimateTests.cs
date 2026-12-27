using KRAFT.Results.WebApi.Features.Platforms;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class GroupDurationEstimateTests
{
    [Theory]
    [InlineData(13, 3, 45)]
    [InlineData(11, 3, 35)]
    [InlineData(9, 3, 30)]
    [InlineData(14, 1, 60)]
    [InlineData(20, 1, 85)]
    [InlineData(10, 2, 35)]
    public void EstimatesOneLift_ByLiftersAndNumberOfLifts(int lifters, int lifts, int expectedMinutes)
    {
        // Act
        TimeSpan duration = GroupDurationEstimate.ForOneLift(lifters, lifts);

        // Assert
        duration.ShouldBe(TimeSpan.FromMinutes(expectedMinutes));
    }

    [Theory]
    [InlineData(6, 20)]
    [InlineData(5, 20)]
    [InlineData(4, 20)]
    [InlineData(3, 20)]
    [InlineData(2, 15)]
    [InlineData(1, 10)]
    public void AddsMinutesPerRound_ForSmallGroups(int lifters, int expectedMinutes)
    {
        // Act
        TimeSpan duration = GroupDurationEstimate.ForOneLift(lifters, 3);

        // Assert
        duration.ShouldBe(TimeSpan.FromMinutes(expectedMinutes));
    }

    [Fact]
    public void RoundsHalvesUp()
    {
        // 25 lifters × 3 × 1.1 = 82.5, half way between 80 and 85.
        // Act
        TimeSpan duration = GroupDurationEstimate.ForOneLift(25, 3);

        // Assert
        duration.ShouldBe(TimeSpan.FromMinutes(85));
    }

    [Fact]
    public void TakesNoTime_ForAnEmptyGroup()
    {
        // Act
        TimeSpan duration = GroupDurationEstimate.ForOneLift(0, 3);

        // Assert
        duration.ShouldBe(TimeSpan.Zero);
    }
}
