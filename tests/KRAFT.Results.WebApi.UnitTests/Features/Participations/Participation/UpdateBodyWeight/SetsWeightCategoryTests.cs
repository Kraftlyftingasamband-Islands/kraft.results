using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.UpdateBodyWeight;

public sealed class SetsWeightCategoryTests
{
    [Fact]
    public void SetsWeightAndWeightCategory_WhenWeightChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateBodyWeight(BodyWeight.Create(90.0m).FromResult(), 2, "testuser");

        // Assert
        participation.Weight.Value.ShouldBe(90.0m);
        participation.WeightCategoryId.ShouldBe(2);
    }

    [Fact]
    public void KeepsWeightCategory_WhenWeightIsUnchanged()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateBodyWeight(BodyWeight.Create(83.5m).FromResult(), 2, "testuser");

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
