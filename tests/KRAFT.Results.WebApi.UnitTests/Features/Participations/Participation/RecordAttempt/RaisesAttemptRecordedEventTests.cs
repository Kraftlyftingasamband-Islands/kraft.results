using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.RecordAttempt;

public sealed class RaisesAttemptRecordedEventTests
{
    [Fact]
    public void RaisesAttemptRecordedEvent()
    {
        // Arrange
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
        ParticipationTestHelper.SetProperty(participation, nameof(WebApi.Features.Participations.Participation.ParticipationId), 42);

        // Act
        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 200m, good: true, createdBy: "testuser", new ResultInputs(BannedOnMeetDate: false, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]));

        // Assert
        participation.DomainEvents.Count.ShouldBe(2);
        IDomainEvent secondEvent = participation.DomainEvents.Last();
        AttemptRecordedEvent recordedEvent = secondEvent.ShouldBeOfType<AttemptRecordedEvent>();
        recordedEvent.ParticipationId.ShouldBe(42);
        participation.Attempts.Single().Weight.ShouldBe(200m);
        participation.Squat.ShouldBe(200m);
    }
}
