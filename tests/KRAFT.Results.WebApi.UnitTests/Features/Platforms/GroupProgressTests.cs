using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class GroupProgressTests
{
    private static readonly Discipline[] Powerlifting = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];
    private static readonly OrderGroup GroupOne = new(10, DayPart.First, 1);
    private static readonly OrderGroup GroupTwo = new(20, DayPart.First, 2);
    private static readonly OrderGroup GroupThree = new(30, DayPart.First, 3);
    private static readonly OrderGroup SecondPartOne = new(40, DayPart.Second, 1);
    private static readonly DateTime Noon = new(2027, 4, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CountsEveryRoundLeftInTheLift_TheCurrentOneIncluded()
    {
        // Arrange
        OrderLifter[] lifters = [.. Enumerable.Range(1, 8).Select(i => new OrderLifter(i, GroupOne.GroupId, i, $"L{i}"))];
        OrderAttempt[] attempts = [
            .. lifters.Select(l => Judged(l.ParticipationId, 1)),
            Judged(1, 2),
            Judged(2, 2),
        ];

        // Act
        int left = GroupProgress.LiftsLeft(GroupOne.GroupId, Discipline.Squat, lifters, attempts, OrderActions.None);

        // Assert
        left.ShouldBe(14);
    }

    [Fact]
    public void CountsALifterWithoutAnOpener()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, GroupOne.GroupId, 1, "A")];

        // Act
        int left = GroupProgress.LiftsLeft(GroupOne.GroupId, Discipline.Squat, lifters, [], OrderActions.None);

        // Assert
        left.ShouldBe(3);
    }

    [Fact]
    public void LeavesOutSkippedRounds()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, GroupOne.GroupId, 1, "A")];
        OrderActions actions = new([new OrderSkip(1, Discipline.Squat, 2, 100m)], [], new HashSet<int>());

        // Act
        int left = GroupProgress.LiftsLeft(GroupOne.GroupId, Discipline.Squat, lifters, [Judged(1, 1)], actions);

        // Assert
        left.ShouldBe(1);
    }

    [Fact]
    public void LeavesOutWithdrawnLifters()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, GroupOne.GroupId, 1, "A"), new(2, GroupOne.GroupId, 2, "B")];
        OrderActions actions = new([], [], new HashSet<int> { 2 });

        // Act
        int left = GroupProgress.LiftsLeft(GroupOne.GroupId, Discipline.Squat, lifters, [], actions);

        // Assert
        left.ShouldBe(3);
    }

    [Fact]
    public void CountsOnlyTheGroupsLiftersInTheGivenLift()
    {
        // Arrange
        OrderLifter[] lifters = [new(1, GroupOne.GroupId, 1, "A"), new(2, GroupTwo.GroupId, 2, "B")];
        OrderAttempt[] attempts = [Judged(1, 1, Discipline.Squat), Judged(1, 1, Discipline.Bench)];

        // Act
        int left = GroupProgress.LiftsLeft(GroupOne.GroupId, Discipline.Bench, lifters, attempts, OrderActions.None);

        // Assert
        left.ShouldBe(2);
    }

    [Fact]
    public void TheNextGroup_IsTheNextByNumberInTheSameLift()
    {
        // Act
        OrderPosition? next = GroupProgress.NextGroup([GroupThree, GroupTwo, GroupOne], Powerlifting, LiftersIn(GroupOne, GroupTwo, GroupThree), new(GroupOne, Discipline.Squat, 2));

        // Assert
        next.ShouldBe(new OrderPosition(GroupTwo, Discipline.Squat, 1));
    }

    [Fact]
    public void TheNextGroup_AfterThePartsLastGroup_IsItsFirstGroupWithTheNextLift()
    {
        // Act
        OrderPosition? next = GroupProgress.NextGroup([GroupOne, GroupTwo], Powerlifting, LiftersIn(GroupOne, GroupTwo), new(GroupTwo, Discipline.Squat, 3));

        // Assert
        next.ShouldBe(new OrderPosition(GroupOne, Discipline.Bench, 1));
    }

    [Fact]
    public void TheNextGroup_AfterThePartsLastLift_IsTheNextPartsFirstGroupWithItsFirstLift()
    {
        // Act
        OrderPosition? next = GroupProgress.NextGroup([GroupOne, SecondPartOne], Powerlifting, LiftersIn(GroupOne, SecondPartOne), new(GroupOne, Discipline.Deadlift, 1));

        // Assert
        next.ShouldBe(new OrderPosition(SecondPartOne, Discipline.Squat, 1));
    }

    [Fact]
    public void TheNextGroup_IsNone_AfterThePlatformsLastLift()
    {
        // Act
        OrderPosition? next = GroupProgress.NextGroup([GroupOne, GroupTwo], [Discipline.Bench], LiftersIn(GroupOne, GroupTwo), new(GroupTwo, Discipline.Bench, 1));

        // Assert
        next.ShouldBeNull();
    }

    [Fact]
    public void TheNextGroup_SkipsAGroupWithoutLifters()
    {
        // Act
        OrderPosition? next = GroupProgress.NextGroup([GroupOne, GroupTwo, GroupThree], Powerlifting, LiftersIn(GroupOne, GroupThree), new(GroupOne, Discipline.Squat, 1));

        // Assert
        next.ShouldBe(new OrderPosition(GroupThree, Discipline.Squat, 1));
    }

    private static OrderLifter[] LiftersIn(params OrderGroup[] groups) =>
        [.. groups.Select((g, i) => new OrderLifter(i + 1, g.GroupId, i + 1, $"L{i + 1}"))];

    private static OrderAttempt Judged(int participationId, short round, Discipline discipline = Discipline.Squat) =>
        new(participationId, discipline, round, 100m, Good: true, Noon);
}
