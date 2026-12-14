using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.AssignRanking;

public sealed class StoresRankingTests
{
    [Theory]
    [InlineData(1, 12)]
    [InlineData(0, 0)]
    public void StoresPlaceAndTeamPoints_ExactlyAsGiven(int place, int teamPoints)
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.AssignRanking(new Ranking(place, teamPoints));

        // Assert
        participation.Place.ShouldBe(place);
        participation.TeamPoints.ShouldBe(teamPoints);
    }

    [Fact]
    public void ClearsPlaceAndTeamPoints_WhenRankingIsZeroAndNull()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        participation.AssignRanking(new Ranking(3, 8));

        // Act
        participation.AssignRanking(new Ranking(0, null));

        // Assert
        participation.Place.ShouldBe(0);
        participation.TeamPoints.ShouldBeNull();
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        return WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
    }
}
