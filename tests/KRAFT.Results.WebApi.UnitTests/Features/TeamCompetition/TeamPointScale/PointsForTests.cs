using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.TeamCompetition.TeamPointScale;

public sealed class PointsForTests
{
    [Theory]
    [InlineData(1, 12)]
    [InlineData(2, 9)]
    [InlineData(3, 8)]
    [InlineData(4, 7)]
    [InlineData(5, 6)]
    [InlineData(6, 5)]
    [InlineData(7, 4)]
    [InlineData(8, 3)]
    [InlineData(9, 2)]
    [InlineData(10, 1)]
    [InlineData(11, 0)]
    [InlineData(100, 0)]
    public void ReturnsPointsForPlace(int place, int expectedPoints)
    {
        WebApi.Features.TeamCompetition.TeamPointScale.PointsFor(place).ShouldBe(expectedPoints);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ReturnsZero_WhenPlaceIsNotPositive(int place)
    {
        WebApi.Features.TeamCompetition.TeamPointScale.PointsFor(place).ShouldBe(0);
    }
}
