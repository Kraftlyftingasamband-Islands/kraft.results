using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.RemoveAttempt;

public sealed class RemoveAttemptTests
{
    private static readonly ResultInputs NotBanned = new(BannedOnMeetDate: false, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
    private static readonly ResultInputs Banned = new(BannedOnMeetDate: true, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);

    [Fact]
    public void RemovesAttemptAndRecomputesTotal_WhenOtherAttemptsRemain()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateFullParticipation(NotBanned);
        participation.RecordAttempt(Discipline.Squat, round: 2, weight: 110m, good: true, createdBy: "test", NotBanned);
        Attempt secondSquat = participation.Attempts.Single(a => a.Discipline == Discipline.Squat && a.Round == 2);

        // Act
        participation.RemoveAttempt(secondSquat, NotBanned);

        // Assert
        participation.Attempts.ShouldNotContain(secondSquat);
        participation.Squat.ShouldBe(100m);
        participation.Total.ShouldBe(280m);
        participation.Disqualified.ShouldBeFalse();
    }

    [Fact]
    public void Disqualifies_WhenRemovedAttemptWasOnlyGoodLiftOfDiscipline()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateFullParticipation(NotBanned);
        Attempt bench = participation.Attempts.Single(a => a.Discipline == Discipline.Bench);

        // Act
        participation.RemoveAttempt(bench, NotBanned);

        // Assert
        participation.Benchpress.ShouldBe(0m);
        participation.Total.ShouldBe(0m);
        participation.Disqualified.ShouldBeTrue();
    }

    [Fact]
    public void ResetsResultAndClearsDisqualification_WhenLastAttemptIsRemoved()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: true, createdBy: "test", NotBanned);
        participation.Disqualified.ShouldBeTrue(); // pre-condition: bench and deadlift missing
        Attempt squat = participation.Attempts.Single();

        // Act
        participation.RemoveAttempt(squat, NotBanned);

        // Assert
        participation.Attempts.ShouldBeEmpty();
        participation.Squat.ShouldBe(0m);
        participation.Benchpress.ShouldBe(0m);
        participation.Deadlift.ShouldBe(0m);
        participation.Total.ShouldBe(0m);
        participation.Disqualified.ShouldBeFalse();
    }

    [Fact]
    public void KeepsBannedLifterDisqualified_WhenAttemptsRemain()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateFullParticipation(Banned);
        participation.RecordAttempt(Discipline.Squat, round: 2, weight: 110m, good: true, createdBy: "test", Banned);
        Attempt secondSquat = participation.Attempts.Single(a => a.Discipline == Discipline.Squat && a.Round == 2);

        // Act
        participation.RemoveAttempt(secondSquat, Banned);

        // Assert
        participation.Disqualified.ShouldBeTrue();
    }

    [Fact]
    public void RaisesNoEvent()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateFullParticipation(NotBanned);
        participation.ClearDomainEvents();
        Attempt squat = participation.Attempts.Single(a => a.Discipline == Discipline.Squat);

        // Act
        participation.RemoveAttempt(squat, NotBanned);

        // Assert
        participation.DomainEvents.ShouldBeEmpty();
    }

    private static WebApi.Features.Participations.Participation CreateFullParticipation(ResultInputs inputs)
    {
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: true, createdBy: "test", inputs);
        participation.RecordAttempt(Discipline.Bench, round: 1, weight: 60m, good: true, createdBy: "test", inputs);
        participation.RecordAttempt(Discipline.Deadlift, round: 1, weight: 120m, good: true, createdBy: "test", inputs);
        return participation;
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        return WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
    }
}
