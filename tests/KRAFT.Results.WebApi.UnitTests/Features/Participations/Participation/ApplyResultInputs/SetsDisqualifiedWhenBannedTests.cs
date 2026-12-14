using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.ApplyResultInputs;

public sealed class SetsDisqualifiedWhenBannedTests
{
    [Fact]
    public void SetsDisqualifiedTrueAndKeepsTotal_WhenBannedOnMeetDate()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipationWithGoodLifts();

        // Act
        participation.ApplyResultInputs(new ResultInputs(BannedOnMeetDate: true, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]));

        // Assert
        participation.Disqualified.ShouldBeTrue();
        participation.Total.ShouldBe(280m);
    }

    [Fact]
    public void SetsDisqualifiedFalse_WhenNotBannedOnMeetDate()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipationWithGoodLifts();
        participation.ApplyResultInputs(new ResultInputs(BannedOnMeetDate: true, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]));

        // Act
        participation.ApplyResultInputs(new ResultInputs(BannedOnMeetDate: false, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]));

        // Assert
        participation.Disqualified.ShouldBeFalse();
    }

    [Fact]
    public void SetsDisqualifiedTrue_WhenBannedAndBombedOut()
    {
        // Arrange
        ResultInputs banned = new(BannedOnMeetDate: true, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();

        // Act
        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: false, createdBy: "test", banned);
        participation.RecordAttempt(Discipline.Squat, round: 2, weight: 100m, good: false, createdBy: "test", banned);
        participation.RecordAttempt(Discipline.Squat, round: 3, weight: 100m, good: false, createdBy: "test", banned);
        participation.RecordAttempt(Discipline.Bench, round: 1, weight: 60m, good: true, createdBy: "test", banned);
        participation.RecordAttempt(Discipline.Deadlift, round: 1, weight: 120m, good: true, createdBy: "test", banned);

        // Assert
        participation.Disqualified.ShouldBeTrue();
        participation.Total.ShouldBe(0);
    }

    private static WebApi.Features.Participations.Participation CreateParticipationWithGoodLifts()
    {
        ResultInputs notBanned = new(BannedOnMeetDate: false, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();

        participation.RecordAttempt(Discipline.Squat, round: 1, weight: 100m, good: true, createdBy: "test", notBanned);
        participation.RecordAttempt(Discipline.Bench, round: 1, weight: 60m, good: true, createdBy: "test", notBanned);
        participation.RecordAttempt(Discipline.Deadlift, round: 1, weight: 120m, good: true, createdBy: "test", notBanned);

        return participation;
    }
}
