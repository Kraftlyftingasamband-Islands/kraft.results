using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Platforms.Live;
using KRAFT.Results.WebApi.UnitTests.Helpers;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

// Session 1 starts at 11:00. A group of three takes 20 minutes a lift and alone on its platform has 20 minute breaks, so
// the session is expected to end at 12:40.
public sealed class MovedStartsTests
{
    private const int LiftsOfAGroup = 9;

    private static readonly DateOnly Day = new(2027, 4, 24);
    private static readonly IReadOnlyList<Discipline> Lifts = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

    private readonly List<LiftingSession> _sessions = [];
    private readonly List<LiftingGroup> _groups = [];
    private readonly List<OrderLifter> _lifters = [];
    private readonly List<OrderAttempt> _attempts = [];
    private readonly List<OrderSkip> _skips = [];
    private readonly HashSet<int> _withdrawn = [];

    [Fact]
    public void MovesNothing_WhenTheSessionBeforeRunsOnTime()
    {
        // Arrange: nine lifts left to do after the squat, from 11:20.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup, At(11, 20));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBeNull();
    }

    [Fact]
    public void CountsTheShareLeftOfTheCurrentLift_AndTheLaterLiftsWithTheirBreaks()
    {
        // Arrange: at 12:00 three squats are left, so the session ends at 13:26:40, rounded up to 13:30.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, 6, At(12, 0));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 50), IsEstimate: true));
    }

    [Fact]
    public void CountsNoBreakBeforeALiftThatHasBegun()
    {
        // Arrange: at 13:00 eight deadlifts are left, so the session ends at 13:17:46, rounded up to 13:20.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, (LiftsOfAGroup * 2) + 1, At(13, 0));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 40), IsEstimate: true));
    }

    [Fact]
    public void CountsTheWholeBreakRunning_FromTheNewestMark()
    {
        // Arrange: the squat ends at 12:00; the break, the bench press, a break and the deadlift take 80 minutes.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup, At(12, 0));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 40), IsEstimate: true));
    }

    [Fact]
    public void DoesNotRoundAnEndAlreadyOnFiveMinutes()
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup, At(11, 45));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 25), IsEstimate: true));
    }

    [Fact]
    public void TakesTheEndOfThePlatformThatEndsLast()
    {
        // Arrange: platform 1 ends at 13:20 and platform 2, last marked at 12:30, at 13:50.
        LiftingSession session = Session(1, weighIn: new TimeOnly(9, 0));
        LiftingGroup first = Group(session);
        LiftingGroup other = Group(session, platformId: 2);
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup, At(12, 0));
        Done(other, LiftsOfAGroup, At(12, 30));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(14, 10), IsEstimate: true));
    }

    [Fact]
    public void CountsAPlatformWithoutAMarkFromTheSessionStart()
    {
        // Arrange: platform 2, with two groups of three, is expected to end at 13:20 (six 20 minute lifts and two 10
        // minute breaks, from 11:00); platform 1 is finished at 11:30.
        LiftingSession session = Session(1, weighIn: new TimeOnly(9, 0));
        LiftingGroup first = Group(session);
        Group(session, platformId: 2);
        Group(session, platformId: 2);
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup * 3, At(11, 30));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert: the planned gap is below nothing, as the session is expected to end at 13:20.
        moved.ShouldBe(new MovedStart(At(13, 20), IsEstimate: true));
    }

    [Fact]
    public void EndsAtTheNewestMarkRoundedUpToAMinute_OnceEveryLiftIsDone()
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup * 3, At(12, 50).AddSeconds(30));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 11), IsEstimate: false));
    }

    [Fact]
    public void LeavesOutAWithdrawnLifter()
    {
        // Arrange: two lifters take 15 minutes a lift, so from 12:00 the three squats left of nine are none of six.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        _withdrawn.Add(_lifters[2].ParticipationId);
        Done(first, 2, At(12, 0));

        // Act: four squats of six are left (10 minutes), then 70 minutes: 13:20.
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 40), IsEstimate: true));
    }

    [Fact]
    public void CountsASkippedRoundAsDone()
    {
        // Arrange: eight squats judged and the ninth skipped leave the break and 60 minutes.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, 8, At(12, 0));
        _skips.Add(new OrderSkip(_lifters[2].ParticipationId, Discipline.Squat, 3, null, DateTime.UnixEpoch));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 40), IsEstimate: true));
    }

    [Fact]
    public void MovesNothing_BeforeTheFirstMark()
    {
        // Arrange
        Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBeNull();
    }

    [Fact]
    public void MovesNothing_WhenNoLiftDoneHasAJudgedTime()
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup * 3, judgedAt: null);

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBeNull();
    }

    [Theory]
    [InlineData(11, 0, 13, 40)] // A gap of 20 minutes is kept: 13:20 and 20 minutes.
    [InlineData(12, 0, 14, 0)] // A gap of 80 minutes counts as 30, so 13:50 is before the announced 14:00.
    [InlineData(10, 0, 13, 20)] // A gap below nothing counts as none.
    public void AddsThePlannedGap_OfNoneToThirtyMinutes(int weighInHour, int weighInMinute, int startHour, int startMinute)
    {
        // Arrange: the session before ends at 13:20.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(weighInHour, weighInMinute)));
        Done(first, LiftsOfAGroup, At(12, 0));

        // Act
        DateTime start = MovedStartOf(2)?.Start ?? At(weighInHour + 2, weighInMinute);

        // Assert
        start.ShouldBe(At(startHour, startMinute));
    }

    [Theory]
    [InlineData(10, 40)] // No gap: session 2 starts at 12:40.
    [InlineData(10, 50)]
    [InlineData(11, 10)]
    public void MovesNothing_WhenASessionEndsAsPlanned(int weighInHour, int weighInMinute)
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(weighInHour, weighInMinute)));
        Done(first, LiftsOfAGroup * 3, At(12, 40));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBeNull();
    }

    [Fact]
    public void MovesASuggestedStart()
    {
        // Arrange: session 2 is suggested to start at 13:30, 50 minutes after 12:40, of which 30 are kept.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: null));
        Done(first, LiftsOfAGroup * 3, At(13, 10));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 40), IsEstimate: false));
    }

    [Fact]
    public void NeverStartsEarlierThanAnnounced()
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup * 3, At(11, 30));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBeNull();
    }

    [Fact]
    public void MovesTheThirdSession_ByTheMovedEndOfASecondWithoutAMark()
    {
        // Arrange: session 2 moves from 13:00 to 13:40, so it ends 40 minutes after 14:40; session 3 follows with its
        // planned gap of 20 minutes.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Group(Session(3, weighIn: new TimeOnly(13, 0)));
        Done(first, LiftsOfAGroup, At(12, 0));

        // Act
        MovedStart? moved = MovedStartOf(3);

        // Assert
        moved.ShouldBe(new MovedStart(At(15, 40), IsEstimate: true));
    }

    [Fact]
    public void EndsAnEmptySessionAtItsMovedStart()
    {
        // Arrange: session 2 has no group, so it is expected to end when it starts, at 13:00.
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Session(2, weighIn: new TimeOnly(11, 0));
        Group(Session(3, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup * 3, At(13, 0));

        // Act
        MovedStart? moved = MovedStartOf(3);

        // Assert
        moved.ShouldBe(new MovedStart(At(13, 20), IsEstimate: true));
    }

    [Fact]
    public void MovesNothingAfterASessionWithTypedResults_EvenWhenItsOwnStartHasMoved()
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        LiftingGroup second = Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Group(Session(3, weighIn: new TimeOnly(13, 0)));
        Done(first, LiftsOfAGroup, At(12, 0));
        Done(second, 1, judgedAt: null);

        // Act
        MovedStart? moved = MovedStartOf(3);

        // Assert
        moved.ShouldBeNull();
    }

    [Fact]
    public void MovesNothing_OnAnotherDayThanTheSessions()
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: new TimeOnly(9, 0)));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup, At(12, 0));

        // Act
        IReadOnlyDictionary<int, MovedStart> moved = Calculate(Day.AddDays(1));

        // Assert
        moved.ShouldBeEmpty();
    }

    [Fact]
    public void MovesNothing_AfterASessionWithoutAStart()
    {
        // Arrange
        LiftingGroup first = Group(Session(1, weighIn: null));
        Group(Session(2, weighIn: new TimeOnly(11, 0)));
        Done(first, LiftsOfAGroup, At(12, 0));

        // Act
        MovedStart? moved = MovedStartOf(2);

        // Assert
        moved.ShouldBeNull();
    }

    private static DateTime At(int hour, int minute) => Day.ToDateTime(new TimeOnly(hour, minute));

    private LiftingSession Session(int id, TimeOnly? weighIn)
    {
        LiftingSession session = LiftingSession.Create(meetId: 1, number: id, Day);
        ParticipationTestHelper.SetProperty(session, nameof(LiftingSession.LiftingSessionId), id);
        session.WeighInAt(weighIn);
        _sessions.Add(session);
        return session;
    }

    // A group of three lifters.
    private LiftingGroup Group(LiftingSession session, int platformId = 1)
    {
        LiftingGroup group = LiftingGroup.Create(platformId, session, number: _groups.Count + 1);
        ParticipationTestHelper.SetProperty(group, nameof(LiftingGroup.LiftingGroupId), group.Number);
        ParticipationTestHelper.SetProperty(group, nameof(LiftingGroup.LiftingSessionId), session.LiftingSessionId);
        _groups.Add(group);
        _lifters.AddRange(Enumerable.Range(1, 3).Select(i => new OrderLifter((group.Number * 10) + i, group.Number, i, $"Lifter {i}")));
        return group;
    }

    // The group's first lifts in lifting order, the last of them judged at the given time.
    private void Done(LiftingGroup lifting, int count, DateTime? judgedAt)
    {
        List<OrderAttempt> lifts =
        [
            .. from discipline in Lifts
               from round in Enumerable.Range(1, 3)
               from lifter in _lifters.Where(l => l.GroupId == lifting.LiftingGroupId && !_withdrawn.Contains(l.ParticipationId))
               select new OrderAttempt(lifter.ParticipationId, discipline, (short)round, 100m, Good: true, judgedAt),
        ];

        _attempts.AddRange(lifts.Take(count));
    }

    private IReadOnlyDictionary<int, MovedStart> Calculate(DateOnly today)
    {
        Dictionary<int, int> liftersByGroup = _lifters.CountBy(l => l.GroupId).ToDictionary();
        MeetTimetable timetable = new(_sessions, _groups, liftersByGroup, Lifts.Count);

        return MovedStarts.Calculate(_sessions, _groups, timetable, Lifts, _lifters, _attempts, new OrderActions(_skips, [], _withdrawn), today);
    }

    private MovedStart? MovedStartOf(int sessionId) => Calculate(Day).GetValueOrDefault(sessionId);
}
