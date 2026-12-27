using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.UpdateAttempt;

public sealed class OrderTests
{
    private static readonly ResultInputs _inputs = new(BannedOnMeetDate: false, RequiredDisciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift]);

    [Fact]
    public void RefusesAttemptLighterThanEarlierRound()
    {
        WebApi.Features.Participations.Participation participation = Create();
        Seed(participation, (Discipline.Squat, 1, 200m, true), (Discipline.Squat, 2, 200m, true));

        AssertRefused(participation, Discipline.Squat, 2, 190m);
    }

    [Fact]
    public void RefusesAttemptHeavierThanLaterRound()
    {
        WebApi.Features.Participations.Participation participation = Create();
        Seed(participation, (Discipline.Squat, 2, 200m, true), (Discipline.Squat, 3, 200m, true));

        AssertRefused(participation, Discipline.Squat, 2, 210m);
    }

    [Fact]
    public void AcceptsEqualWeights()
    {
        WebApi.Features.Participations.Participation participation = Create();
        Seed(participation, (Discipline.Squat, 1, 200m, true), (Discipline.Squat, 2, 250m, true));

        Result result = Call(participation, Discipline.Squat, 2, 200m);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void CountsFailedEarlierRound()
    {
        WebApi.Features.Participations.Participation participation = Create();
        Seed(participation, (Discipline.Squat, 1, 200m, false), (Discipline.Squat, 2, 200m, true));

        AssertRefused(participation, Discipline.Squat, 2, 190m);
    }

    [Fact]
    public void IgnoresOtherDiscipline()
    {
        WebApi.Features.Participations.Participation participation = Create();
        Seed(participation, (Discipline.Bench, 1, 200m, true), (Discipline.Squat, 2, 200m, true));

        Result result = Call(participation, Discipline.Squat, 2, 100m);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void IgnoresRoundOfWeightZero()
    {
        WebApi.Features.Participations.Participation participation = Create();
        Seed(participation, (Discipline.Squat, 1, 0m, false), (Discipline.Squat, 2, 200m, true));

        Result result = Call(participation, Discipline.Squat, 2, 100m);

        result.IsSuccess.ShouldBeTrue();
    }

    private static WebApi.Features.Participations.Participation Create()
    {
        User creator = new UserBuilder().Build();
        WebApi.Features.Participations.Participation participation = WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
        ParticipationTestHelper.SetProperty(participation, nameof(WebApi.Features.Participations.Participation.ParticipationId), 42);
        return participation;
    }

    private static void Seed(WebApi.Features.Participations.Participation participation, params (Discipline Discipline, short Round, decimal Weight, bool Good)[] attempts)
    {
        foreach ((Discipline discipline, short round, decimal weight, bool good) in attempts)
        {
            participation.RecordAttempt(discipline, round, weight, good, "testuser", _inputs).IsSuccess.ShouldBeTrue();
        }
    }

    private static void AssertRefused(WebApi.Features.Participations.Participation participation, Discipline discipline, short round, decimal weight)
    {
        int attempts = participation.Attempts.Count;
        int events = participation.DomainEvents.Count;
        decimal squat = participation.Squat;
        decimal total = participation.Total;

        Result result = Call(participation, discipline, round, weight);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(MeetErrors.AttemptOutOfOrder);
        participation.Attempts.Count.ShouldBe(attempts);
        participation.DomainEvents.Count.ShouldBe(events);
        participation.Squat.ShouldBe(squat);
        participation.Total.ShouldBe(total);
    }

    private static Result Call(WebApi.Features.Participations.Participation participation, Discipline discipline, short round, decimal weight)
    {
        Attempt attempt = participation.Attempts.Single(a => a.Discipline == discipline && a.Round == round);
        return participation.UpdateAttempt(attempt, weight, good: true, modifiedBy: "testuser", _inputs);
    }
}
