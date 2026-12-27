using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Services;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Platforms;

public sealed class MeetOperatorAccessTests
{
    private static readonly DateOnly StartDate = new(2027, 3, 13);
    private static readonly DateOnly LastDay = new(2027, 3, 14);
    private static readonly MeetDays TwoDayMeet = new(StartDate, LastDay);

    [Fact]
    public void Admits_MeetOperator_OnTheLastDayOfTheMeet()
    {
        // Act
        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(Caller("MeetOperator"), TwoDayMeet, ClockAt(LastDay, 23, 59));

        // Assert
        access.IsSuccess.ShouldBeTrue();
        access.FromResult().IsAdmin.ShouldBeFalse();
    }

    [Fact]
    public void Admits_MeetOperator_BeforeTheMeet()
    {
        // Act
        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(Caller("MeetOperator"), TwoDayMeet, ClockAt(StartDate.AddDays(-10), 12, 0));

        // Assert
        access.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void RefusesWithMeetEnded_MeetOperator_TheDayAfterTheLastDay()
    {
        // Act
        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(Caller("MeetOperator"), TwoDayMeet, ClockAt(LastDay.AddDays(1), 0, 0));

        // Assert
        access.IsFailure.ShouldBeTrue();
        access.Error.Code.ShouldBe("MeetOperators.MeetEnded");
    }

    [Fact]
    public void TreatsUnsetEndDateAsOneDayMeet()
    {
        // Arrange
        MeetDays unsetEnd = new(StartDate, DateOnly.MinValue);

        // Act
        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(Caller("MeetOperator"), unsetEnd, ClockAt(StartDate.AddDays(1), 0, 0));

        // Assert
        access.Error.Code.ShouldBe("MeetOperators.MeetEnded");
    }

    [Fact]
    public void Admits_Admin_AfterTheMeet()
    {
        // Act
        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(Caller("Admin"), TwoDayMeet, ClockAt(LastDay.AddYears(1), 12, 0));

        // Assert
        access.IsSuccess.ShouldBeTrue();
        access.FromResult().IsAdmin.ShouldBeTrue();
    }

    [Fact]
    public void Admits_AdminWhoIsAlsoMeetOperator_AfterTheMeet()
    {
        // Act
        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(Caller("Admin", "MeetOperator"), TwoDayMeet, ClockAt(LastDay.AddDays(1), 12, 0));

        // Assert
        access.FromResult().IsAdmin.ShouldBeTrue();
    }

    [Fact]
    public void RefusesWithForbidden_UserWithoutEitherRole()
    {
        // Act
        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(Caller(), TwoDayMeet, ClockAt(StartDate, 12, 0));

        // Assert
        access.Error.Code.ShouldBe("MeetOperators.Forbidden");
    }

    private static FakeHttpContextService Caller(params string[] roles) => new(roles);

    private static FixedTimeProvider ClockAt(DateOnly day, int hour, int minute) =>
        new(new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.Zero));

    private sealed class FakeHttpContextService(string[] roles) : IHttpContextService
    {
        public int? GetUserId() => 1;

        public bool IsInRole(string role) => roles.Contains(role);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
