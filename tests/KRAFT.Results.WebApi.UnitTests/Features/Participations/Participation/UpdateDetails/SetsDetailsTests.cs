using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.UpdateDetails;

public sealed class SetsDetailsTests
{
    [Fact]
    public void SetsWeightAndWeightCategory_WhenWeightChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(90.0m).FromResult(), 1, 2, "testuser");

        // Assert
        participation.Weight.Value.ShouldBe(90.0m);
        participation.WeightCategoryId.ShouldBe(2);
    }

    [Fact]
    public void SetsAgeCategoryAndWeightCategory_WhenAgeCategoryChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(83.5m).FromResult(), 3, 2, "testuser");

        // Assert
        participation.AgeCategoryId.ShouldBe(3);
        participation.WeightCategoryId.ShouldBe(2);
    }

    [Fact]
    public void KeepsWeightCategory_WhenWeightAndAgeCategoryAreUnchanged()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(83.5m).FromResult(), 1, 2, "testuser");

        // Assert
        participation.WeightCategoryId.ShouldBe(1);
    }

    [Fact]
    public void KeepsClub()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(90.0m).FromResult(), 3, 2, "testuser");

        // Assert
        participation.ClubId.ShouldBe(5);
    }

    [Fact]
    public void SetsModifiedBy()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(83.5m).FromResult(), 1, 1, "editor");

        // Assert
        participation.ModifiedBy.ShouldBe("editor");
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        return WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m, clubId: 5).FromResult();
    }
}
