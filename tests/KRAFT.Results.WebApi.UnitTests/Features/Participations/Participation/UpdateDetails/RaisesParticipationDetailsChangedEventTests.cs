using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.UpdateDetails;

public sealed class RaisesParticipationDetailsChangedEventTests
{
    [Fact]
    public void RaisesOneEvent_WhenWeightChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(90.0m).FromResult(), 1, 2, 5, "testuser");

        // Assert
        ParticipationDetailsChangedEvent raisedEvent = participation.DomainEvents.OfType<ParticipationDetailsChangedEvent>().ShouldHaveSingleItem();
        raisedEvent.ParticipationId.ShouldBe(42);
        raisedEvent.Previous.ShouldBe(new RankingGroup(1, 1, 1));
    }

    [Fact]
    public void RaisesOneEvent_WhenAgeCategoryChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(83.5m).FromResult(), 3, 1, 5, "testuser");

        // Assert
        participation.DomainEvents.OfType<ParticipationDetailsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesOneEvent_WhenWeightAndAgeCategoryChange()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(90.0m).FromResult(), 3, 2, 5, "testuser");

        // Assert
        participation.DomainEvents.OfType<ParticipationDetailsChangedEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void RaisesNoEvent_WhenOnlyClubChanges()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.UpdateDetails(BodyWeight.Create(83.5m).FromResult(), 1, 1, 7, "testuser");

        // Assert
        participation.DomainEvents.OfType<ParticipationDetailsChangedEvent>().ShouldBeEmpty();
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m, clubId: 5).FromResult();
        ParticipationTestHelper.SetProperty(participation, nameof(WebApi.Features.Participations.Participation.ParticipationId), 42);
        return participation;
    }
}
