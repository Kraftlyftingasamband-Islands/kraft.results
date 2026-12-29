using KRAFT.Results.WebApi.Features.Platforms;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class MeetTimetableTests
{
    private static readonly DateOnly Day = new(2027, 4, 24);

    [Fact]
    public void RunsTheWeighInForAnHourAndAHalf_AndStartsLiftingTwoHoursAfterItStarts()
    {
        // Arrange
        LiftingSession session = LiftingSession.Create(meetId: 1, number: 1, Day);
        session.WeighInAt(new TimeOnly(9, 0));
        LiftingGroup group = LiftingGroup.Create(platformId: 1, session, number: 1);

        // Act
        SessionTimes? times = new MeetTimetable([session], [group], new Dictionary<int, int>(), lifts: 3).For(session);

        // Assert
        times.ShouldNotBeNull();
        times.WeighInTo.ShouldBe(At(10, 30));
        times.StartsAt.ShouldBe(At(11, 0));
    }

    [Fact]
    public void HasNoTimes_ForTheFirstSessionWithoutATypedTime()
    {
        // Arrange
        LiftingSession session = LiftingSession.Create(meetId: 1, number: 1, Day);
        LiftingGroup group = LiftingGroup.Create(platformId: 1, session, number: 1);
        MeetTimetable timetable = new([session], [group], new Dictionary<int, int>(), lifts: 3);

        // Act
        SessionTimes? times = timetable.For(session);

        // Assert
        times.ShouldBeNull();
        timetable.ExpectedEnd.ShouldBeNull();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void LacksATime_OnlyWhenASessionWithoutAWeighInStartHasLifters(int lifters, bool expected)
    {
        // Arrange
        LiftingSession session = LiftingSession.Create(meetId: 1, number: 1, Day);
        LiftingGroup group = LiftingGroup.Create(platformId: 1, session, number: 1);
        Dictionary<int, int> liftersByGroup = new() { [group.LiftingGroupId] = lifters };

        // Act
        MeetTimetable timetable = new([session], [group], liftersByGroup, lifts: 3);

        // Assert
        timetable.LacksATimeForLifters.ShouldBe(expected);
    }

    private static DateTime At(int hour, int minute) => Day.ToDateTime(new TimeOnly(hour, minute));
}
