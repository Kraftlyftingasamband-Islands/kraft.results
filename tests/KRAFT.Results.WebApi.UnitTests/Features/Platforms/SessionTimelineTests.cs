using KRAFT.Results.WebApi.Features.Platforms;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class SessionTimelineTests
{
    private static readonly DateTime Day = new(2027, 4, 24, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StartsTheLaterGroup_WhenTheFirstFinishesItsFirstLift()
    {
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(11, 0), [13, 13], lifts: 3);

        // Assert
        timeline.Starts.ShouldBe([At(11, 0), At(11, 45)]);
    }

    [Fact]
    public void EndsTwoGroupsOf13InAPowerliftingMeet_At1550()
    {
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(11, 0), [13, 13], lifts: 3);

        // Assert
        timeline.End.ShouldBe(At(15, 50));
    }

    [Fact]
    public void BreaksTwentyMinutesBetweenLifts_WhenTheSessionHasOneGroup()
    {
        // 13 lifters: three lifts of 45 minutes and two breaks of 20.
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(10, 0), [13], lifts: 3);

        // Assert
        timeline.End.ShouldBe(At(12, 55));
    }

    [Theory]
    [InlineData(0, 13)]
    [InlineData(13, 0)]
    public void BreaksTwentyMinutesBetweenLifts_WhenTheOtherGroupIsEmpty(int first, int second)
    {
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(10, 0), [first, second], lifts: 3);

        // Assert
        timeline.End.ShouldBe(At(12, 55));
    }

    [Fact]
    public void HasNoBreak_InAMeetOfOneLift()
    {
        // One lift of 13 lifters in a meet of one lift takes 55 minutes.
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(11, 0), [13, 13], lifts: 1);

        // Assert
        timeline.Starts.ShouldBe([At(11, 0), At(11, 55)]);
        timeline.End.ShouldBe(At(12, 50));
    }

    [Fact]
    public void EndsAtItsStart_WhenEveryGroupIsEmpty()
    {
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(11, 0), [0, 0], lifts: 3);

        // Assert
        timeline.End.ShouldBe(At(11, 0));
    }

    [Fact]
    public void GivesTheStartAndEndOfEachLift_OfOneGroup()
    {
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(10, 0), [13], lifts: 3);

        // Assert
        timeline.Lifts.ShouldHaveSingleItem().ShouldBe([
            new LiftSpan(At(10, 0), At(10, 45)),
            new LiftSpan(At(11, 5), At(11, 50)),
            new LiftSpan(At(12, 10), At(12, 55)),
        ]);
    }

    [Fact]
    public void GivesTheStartOfEachLift_OfTwoGroupsTakingTurns()
    {
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(11, 0), [13, 13], lifts: 3);

        // Assert
        timeline.Lifts.Select(group => group.Select(l => l.Start).ToList()).ShouldBe([
            [At(11, 0), At(12, 40), At(14, 20)],
            [At(11, 45), At(13, 25), At(15, 5)],
        ]);
    }

    [Fact]
    public void GivesAnEmptyGroupNoLifts()
    {
        // Act
        SessionTimeline timeline = SessionTimeline.Simulate(At(10, 0), [0, 13], lifts: 3);

        // Assert
        timeline.Lifts[0].ShouldBeEmpty();
        timeline.Lifts[1].Select(l => l.Start).ShouldBe([At(10, 0), At(11, 5), At(12, 10)]);
    }

    private static DateTime At(int hour, int minute) => Day.AddHours(hour).AddMinutes(minute);
}
