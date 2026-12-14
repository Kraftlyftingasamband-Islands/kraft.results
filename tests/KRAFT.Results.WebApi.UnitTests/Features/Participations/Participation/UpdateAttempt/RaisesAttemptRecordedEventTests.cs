using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.UpdateAttempt;

public sealed class RaisesAttemptRecordedEventTests
{
    [Fact]
    public void RaisesAttemptRecordedEvent()
    {
        // Arrange
        ResultInputs inputs = new(BannedOnMeetDate: false, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
        ParticipationTestHelper.SetProperty(participation, nameof(WebApi.Features.Participations.Participation.ParticipationId), 42);

        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 200m, good: true, createdBy: "testuser", inputs);

        Attempt attempt = participation.Attempts.Single();

        // Act
        participation.UpdateAttempt(attempt, weight: 210m, good: true, modifiedBy: "testuser", inputs);

        // Assert
        participation.DomainEvents.Count.ShouldBe(3);
        IDomainEvent lastEvent = participation.DomainEvents.Last();
        AttemptRecordedEvent recordedEvent = lastEvent.ShouldBeOfType<AttemptRecordedEvent>();
        recordedEvent.ParticipationId.ShouldBe(42);
        attempt.Weight.ShouldBe(210m);
        participation.Squat.ShouldBe(210m);
    }
}
