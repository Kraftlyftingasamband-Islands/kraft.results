using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.UpdateBodyWeight;

public sealed class RaisesBodyWeightChangedEventTests
{
    [Fact]
    public void RaisesBodyWeightChangedEvent_WhenWeightChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateBodyWeight(BodyWeight.Create(90.0m).FromResult(), 2, "testuser");

        // Assert
        BodyWeightChangedEvent raisedEvent = participation.DomainEvents.OfType<BodyWeightChangedEvent>().ShouldHaveSingleItem();
        raisedEvent.ParticipationId.ShouldBe(42);
        raisedEvent.Previous.ShouldBe(new RankingGroup(1, 1, 1));
    }

    [Fact]
    public void RaisesNoEvent_WhenWeightIsUnchanged()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateBodyWeight(BodyWeight.Create(83.5m).FromResult(), 1, "testuser");

        // Assert
        participation.DomainEvents.OfType<BodyWeightChangedEvent>().ShouldBeEmpty();
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
        ParticipationTestHelper.SetProperty(participation, nameof(WebApi.Features.Participations.Participation.ParticipationId), 42);
        return participation;
    }
}
