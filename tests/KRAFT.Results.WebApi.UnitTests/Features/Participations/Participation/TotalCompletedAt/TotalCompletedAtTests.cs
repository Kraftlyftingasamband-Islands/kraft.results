using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.TotalCompletedAt;

public sealed class TotalCompletedAtTests
{
    private static readonly ResultInputs _inputs = new(false, [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);
    private static readonly DateTime _start = new(2026, 5, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void IsLatestOfBestLiftsJudgedTimes()
    {
        WebApi.Features.Participations.Participation participation = Create();
        participation.RecordAttempt(Discipline.Squat, 1, 200m, true, "u", _inputs, _start);
        participation.RecordAttempt(Discipline.Bench, 1, 100m, true, "u", _inputs, _start.AddMinutes(30));
        participation.RecordAttempt(Discipline.Deadlift, 1, 250m, true, "u", _inputs, _start.AddMinutes(60));

        participation.TotalCompletedAt(_inputs.RequiredDisciplines).ShouldBe(_start.AddMinutes(60));
    }

    [Fact]
    public void KeepsJudgedTimeWhenResultIsCorrectedLater()
    {
        WebApi.Features.Participations.Participation participation = Create();
        participation.RecordAttempt(Discipline.Squat, 1, 200m, true, "u", _inputs, _start);
        participation.RecordAttempt(Discipline.Bench, 1, 100m, true, "u", _inputs, _start.AddMinutes(30));
        participation.RecordAttempt(Discipline.Deadlift, 1, 250m, true, "u", _inputs, _start.AddMinutes(60));

        participation.UpdateAttempt(
            participation.Attempts.Single(a => a.Discipline == Discipline.Squat), 205m, true, "u", _inputs);

        participation.TotalCompletedAt(_inputs.RequiredDisciplines).ShouldBe(_start.AddMinutes(60));
    }

    [Fact]
    public void IsNullForResultsTypedInAfterwards()
    {
        WebApi.Features.Participations.Participation participation = Create();
        participation.RecordAttempt(Discipline.Squat, 1, 200m, true, "u", _inputs);

        participation.TotalCompletedAt([Discipline.Squat]).ShouldBeNull();
    }

    private static WebApi.Features.Participations.Participation Create()
    {
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
        ParticipationTestHelper.SetProperty(participation, nameof(WebApi.Features.Participations.Participation.ParticipationId), 42);
        return participation;
    }
}
