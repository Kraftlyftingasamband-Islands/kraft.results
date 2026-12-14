using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.UnitTests.Builders;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Participations.Participation.ApplyResultInputs;

public sealed class CategoryRulesTests
{
    [Theory]
    [InlineData((int)MeetCategory.Powerlifting, 280)]
    [InlineData((int)MeetCategory.Benchpress, 60)]
    [InlineData((int)MeetCategory.Deadlift, 120)]
    [InlineData((int)MeetCategory.PushPull, 180)]
    public void SumsRequiredDisciplines_WhenAllRequiredDisciplinesHaveGoodLift(int category, int expectedTotal)
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        ResultInputs inputs = InputsFor(category);

        // Act
        RecordAll(participation, inputs);

        // Assert
        participation.Total.ShouldBe(expectedTotal);
        participation.Disqualified.ShouldBeFalse();
    }

    [Theory]
    [InlineData((int)MeetCategory.Powerlifting, Discipline.Squat)]
    [InlineData((int)MeetCategory.Powerlifting, Discipline.Bench)]
    [InlineData((int)MeetCategory.Powerlifting, Discipline.Deadlift)]
    [InlineData((int)MeetCategory.Benchpress, Discipline.Bench)]
    [InlineData((int)MeetCategory.Deadlift, Discipline.Deadlift)]
    [InlineData((int)MeetCategory.PushPull, Discipline.Bench)]
    [InlineData((int)MeetCategory.PushPull, Discipline.Deadlift)]
    public void BombsOut_WhenRequiredDisciplineHasNoGoodLift(int category, Discipline failed)
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        ResultInputs inputs = InputsFor(category);

        // Act
        RecordAll(participation, inputs, skip: failed);

        // Assert
        participation.Total.ShouldBe(0m);
        participation.Disqualified.ShouldBeTrue();
    }

    [Theory]
    [InlineData((int)MeetCategory.Benchpress, Discipline.Squat)]
    [InlineData((int)MeetCategory.Benchpress, Discipline.Deadlift)]
    [InlineData((int)MeetCategory.Deadlift, Discipline.Squat)]
    [InlineData((int)MeetCategory.Deadlift, Discipline.Bench)]
    [InlineData((int)MeetCategory.PushPull, Discipline.Squat)]
    public void DoesNotBombOut_WhenNonRequiredDisciplineHasNoGoodLift(int category, Discipline missing)
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        ResultInputs inputs = InputsFor(category);

        // Act
        RecordAll(participation, inputs, skip: missing);

        // Assert
        participation.Total.ShouldBeGreaterThan(0m);
        participation.Disqualified.ShouldBeFalse();
    }

    [Theory]
    [InlineData((int)MeetCategory.Powerlifting, 280)]
    [InlineData((int)MeetCategory.Benchpress, 60)]
    [InlineData((int)MeetCategory.Deadlift, 120)]
    [InlineData((int)MeetCategory.PushPull, 180)]
    public void KeepsTotal_WhenBanned(int category, int expectedTotal)
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        ResultInputs banned = InputsFor(category) with { BannedOnMeetDate = true };

        // Act
        RecordAll(participation, banned);

        // Assert
        participation.Total.ShouldBe(expectedTotal);
        participation.Disqualified.ShouldBeTrue();
    }

    [Theory]
    [InlineData((int)MeetCategory.Powerlifting)]
    [InlineData((int)MeetCategory.Benchpress)]
    [InlineData((int)MeetCategory.Deadlift)]
    [InlineData((int)MeetCategory.PushPull)]
    public void IgnoresRoundFourAttempt_WhenOnlyGoodLiftOfRequiredDisciplineIsRoundFour(int category)
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        ResultInputs inputs = InputsFor(category);
        Discipline required = inputs.RequiredDisciplines[0];

        // Act
        foreach (Discipline discipline in inputs.RequiredDisciplines)
        {
            short round = discipline == required ? (short)4 : (short)1;
            participation.RecordAttempt(discipline, round, 100m, good: true, "test", inputs);
        }

        // Assert
        participation.Total.ShouldBe(0m);
        participation.Disqualified.ShouldBeTrue();
    }

    [Fact]
    public void KeepsBestFromRoundsOneToThree_WhenHeavierRoundFourAttemptIsGood()
    {
        // Arrange
        WebApi.Features.Participations.Participation participation = CreateParticipation();
        ResultInputs inputs = InputsFor((int)MeetCategory.Benchpress);

        // Act
        participation.RecordAttempt(Discipline.Bench, round: 1, weight: 100m, good: true, "test", inputs);
        participation.RecordAttempt(Discipline.Bench, round: 4, weight: 150m, good: true, "test", inputs);

        // Assert
        participation.Benchpress.ShouldBe(100m);
        participation.Total.ShouldBe(100m);
    }

    private static ResultInputs InputsFor(int category) =>
        new(BannedOnMeetDate: false, RequiredDisciplines: ((MeetCategory)category).GetDisciplines());

    private static void RecordAll(
        WebApi.Features.Participations.Participation participation,
        ResultInputs inputs,
        Discipline skip = Discipline.None)
    {
        foreach (Discipline discipline in new[] { Discipline.Squat, Discipline.Bench, Discipline.Deadlift })
        {
            if (discipline == skip)
            {
                continue;
            }

            decimal weight = discipline switch
            {
                Discipline.Squat => 100m,
                Discipline.Bench => 60m,
                _ => 120m,
            };

            participation.RecordAttempt(discipline, round: 1, weight, good: true, "test", inputs);
        }

        if (skip != Discipline.None)
        {
            participation.RecordAttempt(skip, round: 1, weight: 50m, good: false, "test", inputs);
        }
    }

    private static WebApi.Features.Participations.Participation CreateParticipation()
    {
        User creator = new UserBuilder().Build();
        return WebApi.Features.Participations.Participation.Create(
            creator, athleteId: 1, meetId: 1, weightCategoryId: 1, ageCategoryId: 1, bodyWeight: 83.5m).FromResult();
    }
}
