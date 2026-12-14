using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.ApplyResultInputs;

public sealed class SetsDisqualifiedTests
{
    private static readonly ResultInputs NotBanned = new(BannedOnMeetDate: false, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);

    [Fact]
    public void SetsDisqualifiedTrue_WhenAllSquatAttemptsFail()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: false, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Squat, round: 2, weight: 100m, good: false, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Squat, round: 3, weight: 100m, good: false, createdBy: "test", NotBanned);

        // Assert
        participation.Disqualified.ShouldBeTrue();
    }

    [Fact]
    public void SetsDisqualifiedFalse_WhenAllDisciplinesHaveAtLeastOneGoodLift()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        // Act
        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: true, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Bench, round: 1, weight: 60m, good: true, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Deadlift, round: 1, weight: 120m, good: true, createdBy: "test", NotBanned);

        // Assert
        participation.Disqualified.ShouldBeFalse();
        participation.Total.ShouldBe(280m);
    }

    [Fact]
    public void SetsDisqualifiedFalse_WhenPreviouslyFailedDisciplineReceivesGoodAttempt()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: false, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Squat, round: 2, weight: 100m, good: false, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Squat, round: 3, weight: 100m, good: false, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Bench, round: 1, weight: 60m, good: true, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Deadlift, round: 1, weight: 120m, good: true, createdBy: "test", NotBanned);
        participation.Disqualified.ShouldBeTrue(); // pre-condition

        Attempt firstSquat = participation.Attempts.Single(a => a.Discipline == Discipline.Squat && a.Round == 1);

        // Act
        participation.UpdateAttempt(firstSquat, weight: 100m, good: true, modifiedBy: "test", NotBanned);

        // Assert
        participation.Disqualified.ShouldBeFalse();
    }

    [Fact]
    public void LeavesResultUnchangedAndRaisesNoEvent_WhenAppliedAgain()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();

        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: true, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Bench, round: 1, weight: 60m, good: true, createdBy: "test", NotBanned);
        participation.RecordAttempt(Discipline.Deadlift, round: 1, weight: 120m, good: true, createdBy: "test", NotBanned);
        participation.ClearDomainEvents();

        // Act
        participation.ApplyResultInputs(NotBanned);
        participation.ApplyResultInputs(NotBanned);

        // Assert
        participation.Total.ShouldBe(280m);
        participation.Disqualified.ShouldBeFalse();
        participation.DomainEvents.ShouldBeEmpty();
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        return WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
    }
}
