using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Meets;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets;

public sealed class PlaceOrderTests
{
    private static readonly DateTime _start = new(2026, 5, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void RanksEarlierCompletionFirstInTie()
    {
        Lifter late = new("late", 500m, 80m, 1, _start.AddMinutes(30));
        Lifter early = new("early", 500m, 80m, 2, _start.AddMinutes(10));

        Order(late, early).ShouldBe(["early", "late"]);
    }

    [Fact]
    public void RanksTieOfThreeByCompletion()
    {
        Lifter a = new("a", 500m, 80m, 1, _start.AddMinutes(20));
        Lifter b = new("b", 500m, 80m, 2, _start.AddMinutes(5));
        Lifter c = new("c", 500m, 80m, 3, _start.AddMinutes(12));

        Order(a, b, c).ShouldBe(["b", "c", "a"]);
    }

    [Fact]
    public void FallsBackToLotForWholeTieWhenATimeIsMissing()
    {
        Lifter a = new("a", 500m, 80m, 1, null);
        Lifter b = new("b", 500m, 80m, 2, _start.AddMinutes(5));
        Lifter c = new("c", 500m, 80m, 3, _start.AddMinutes(1));

        Order(c, b, a).ShouldBe(["a", "b", "c"]);
    }

    [Fact]
    public void FallsBackToLotWhenTimesAreEqual()
    {
        Lifter a = new("a", 500m, 80m, 2, _start);
        Lifter b = new("b", 500m, 80m, 1, _start);

        Order(a, b).ShouldBe(["b", "a"]);
    }

    [Fact]
    public void KeepsTotalAndBodyWeightBeforeTime()
    {
        Lifter heavier = new("heavier", 500m, 90m, 1, _start);
        Lifter lighter = new("lighter", 500m, 80m, 2, _start.AddHours(1));
        Lifter higher = new("higher", 510m, 100m, 3, _start.AddHours(2));

        Order(heavier, lighter, higher).ShouldBe(["higher", "lighter", "heavier"]);
    }

    [Fact]
    public void CompletesAtLatestLiftTime()
    {
        DateTime? completed = PlaceOrder.TotalCompletedAt(
            [Discipline.Squat, Discipline.Bench],
            [
                (Discipline.Squat, 1, 200m, true, _start.AddMinutes(30)),
                (Discipline.Bench, 1, 100m, true, _start.AddMinutes(10)),
            ]);

        completed.ShouldBe(_start.AddMinutes(30));
    }

    [Fact]
    public void UsesEarliestGoodAttemptAtBestWeight()
    {
        DateTime? completed = PlaceOrder.TotalCompletedAt(
            [Discipline.Squat],
            [
                (Discipline.Squat, 1, 200m, false, _start.AddMinutes(1)),
                (Discipline.Squat, 2, 210m, true, _start.AddMinutes(20)),
                (Discipline.Squat, 3, 210m, true, _start.AddMinutes(40)),
            ]);

        completed.ShouldBe(_start.AddMinutes(20));
    }

    [Fact]
    public void IgnoresDisciplinesTheMeetDoesNotRequire()
    {
        DateTime? completed = PlaceOrder.TotalCompletedAt(
            [Discipline.Bench],
            [
                (Discipline.Squat, 1, 200m, true, null),
                (Discipline.Bench, 1, 100m, true, _start),
            ]);

        completed.ShouldBe(_start);
    }

    [Fact]
    public void HasNoCompletionWhenAJudgedTimeIsMissing()
    {
        DateTime? completed = PlaceOrder.TotalCompletedAt(
            [Discipline.Squat, Discipline.Bench],
            [
                (Discipline.Squat, 1, 200m, true, _start),
                (Discipline.Bench, 1, 100m, true, null),
            ]);

        completed.ShouldBeNull();
    }

    [Fact]
    public void IgnoresFourthRoundAttempts()
    {
        DateTime? completed = PlaceOrder.TotalCompletedAt(
            [Discipline.Squat],
            [
                (Discipline.Squat, 1, 200m, true, _start),
                (Discipline.Squat, 4, 250m, true, _start.AddHours(1)),
            ]);

        completed.ShouldBe(_start);
    }

    private static List<string> Order(params Lifter[] lifters) =>
        lifters
            .OrderByPlace(l => l.Total, l => l.BodyWeight, l => l.Lot, l => l.CompletedAt)
            .Select(l => l.Name)
            .ToList();

    private sealed record Lifter(string Name, decimal Total, decimal BodyWeight, int Lot, DateTime? CompletedAt);
}
