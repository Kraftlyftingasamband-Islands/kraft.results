using KRAFT.Results.WebApi.Features.Platforms;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class PartTimelineTests
{
    private static readonly DateTime Day = new(2027, 4, 24, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StartsTheLaterGroup_WhenTheFirstFinishesItsFirstLift()
    {
        // Act
        PartTimeline? timeline = PartTimeline.Simulate([new(At(11, 0), 13), new(null, 13)], lifts: 3);

        // Assert
        timeline.ShouldNotBeNull();
        timeline.Starts.ShouldBe([At(11, 0), At(11, 45)]);
    }

    [Fact]
    public void EndsTwoGroupsOf13InAPowerliftingMeet_At1550()
    {
        // Act
        PartTimeline? timeline = PartTimeline.Simulate([new(At(11, 0), 13), new(null, 13)], lifts: 3);

        // Assert
        timeline!.End.ShouldBe(At(15, 50));
    }

    [Fact]
    public void BreaksTwentyMinutesBetweenLifts_WhenThePartHasOneGroup()
    {
        // 13 lifters: three lifts of 45 minutes and two breaks of 20.
        // Act
        PartTimeline? timeline = PartTimeline.Simulate([new(At(10, 0), 13)], lifts: 3);

        // Assert
        timeline!.End.ShouldBe(At(12, 55));
    }

    [Fact]
    public void KeepsAStoredLaterStart_WhenItIsAfterTheFirstGroupsFirstLift()
    {
        // One lift of 13 lifters in a meet of one lift takes 55 minutes.
        // Act
        PartTimeline? timeline = PartTimeline.Simulate([new(At(11, 0), 13), new(At(12, 0), 13)], lifts: 1);

        // Assert
        timeline!.Starts.ShouldBe([At(11, 0), At(12, 0)]);
        timeline.End.ShouldBe(At(12, 55));
    }

    [Fact]
    public void HasNoTimeline_WhenTheFirstGroupHasNoStart()
    {
        // Act
        PartTimeline? timeline = PartTimeline.Simulate([new(null, 13), new(At(12, 0), 13)], lifts: 3);

        // Assert
        timeline.ShouldBeNull();
    }

    [Fact]
    public void RunsWeighInFromTwoHoursToHalfAnHourBeforeTheStart_AndTheCheckFrom15MinutesAfter()
    {
        // Act
        PreparationTimes times = PreparationTimes.Before(At(11, 0));

        // Assert
        times.ShouldBe(new PreparationTimes(At(9, 0), At(10, 30), At(9, 15), At(10, 30)));
    }

    private static DateTime At(int hour, int minute) => Day.AddHours(hour).AddMinutes(minute);
}
