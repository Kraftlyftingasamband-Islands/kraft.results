using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.UnitTests.Helpers;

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

    [Theory]
    [InlineData(15, 25, 15, 30)]
    [InlineData(15, 30, 16, 0)]
    [InlineData(15, 50, 16, 0)]
    [InlineData(16, 0, 16, 30)]
    public void SuggestsAStartOnTheFirstHourOrHalfHourAfterTheExpectedEndBefore(int endHour, int endMinute, int startHour, int startMinute)
    {
        // Arrange: a session with no lifters ends when it starts, 2 hours after its weigh-in starts.
        LiftingSession before = Session(id: 1);
        before.WeighInAt(new TimeOnly(endHour, endMinute).AddHours(-2));
        LiftingSession session = Session(id: 2);

        // Act
        SessionTimes? times = new MeetTimetable([before, session], [], new Dictionary<int, int>(), lifts: 3).For(session);

        // Assert
        times.ShouldNotBeNull();
        (times.WeighInFrom, times.StartsAt).ShouldBe((At(startHour, startMinute).AddHours(-2), At(startHour, startMinute)));
    }

    [Fact]
    public void SuggestsEachStartFromTheExpectedEndOfTheSuggestedSessionBefore()
    {
        // Arrange: session 2 has three lifters, who take 1 hour and 40 minutes.
        LiftingSession first = Session(id: 1);
        first.WeighInAt(new TimeOnly(9, 0));
        LiftingSession second = Session(id: 2);
        LiftingSession third = Session(id: 3);
        LiftingGroup group = LiftingGroup.Create(platformId: 1, second, number: 1);
        ParticipationTestHelper.SetProperty(group, nameof(LiftingGroup.LiftingGroupId), 1);
        ParticipationTestHelper.SetProperty(group, nameof(LiftingGroup.LiftingSessionId), second.LiftingSessionId);
        Dictionary<int, int> liftersByGroup = new() { [group.LiftingGroupId] = 3 };

        // Act
        SessionTimes? times = new MeetTimetable([first, second, third], [group], liftersByGroup, lifts: 3).For(third);

        // Assert
        times.ShouldNotBeNull();
        (times.WeighInFrom, times.StartsAt).ShouldBe((At(11, 30), At(13, 30)));
    }

    private static LiftingSession Session(int id)
    {
        LiftingSession session = LiftingSession.Create(meetId: 1, number: id, Day);
        ParticipationTestHelper.SetProperty(session, nameof(LiftingSession.LiftingSessionId), id);
        return session;
    }

    private static DateTime At(int hour, int minute) => Day.ToDateTime(new TimeOnly(hour, minute));
}
