using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.SetClub;

public sealed class SetsClubTests
{
    [Fact]
    public void SetsClub()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.SetClub(7);

        // Assert
        participation.ClubId.ShouldBe(7);
    }

    [Fact]
    public void KeepsResultInputs()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.SetClub(7);

        // Assert
        participation.Weight.Value.ShouldBe(83.5m);
        participation.WeightCategoryId.ShouldBe(1);
        participation.AgeCategoryId.ShouldBe(1);
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        return WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m, clubId: 5).FromResult();
    }
}
