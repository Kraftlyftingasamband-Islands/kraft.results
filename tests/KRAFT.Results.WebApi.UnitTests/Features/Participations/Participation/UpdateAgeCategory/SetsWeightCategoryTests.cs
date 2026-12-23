using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.UpdateAgeCategory;

public sealed class SetsWeightCategoryTests
{
    [Fact]
    public void SetsAgeCategoryAndWeightCategory_WhenAgeCategoryChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateAgeCategory(3, 2, "testuser");

        // Assert
        participation.AgeCategoryId.ShouldBe(3);
        participation.WeightCategoryId.ShouldBe(2);
    }

    [Fact]
    public void KeepsWeightCategory_WhenAgeCategoryIsUnchanged()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateAgeCategory(1, 2, "testuser");

        // Assert
        participation.WeightCategoryId.ShouldBe(1);
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        return WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
    }
}
