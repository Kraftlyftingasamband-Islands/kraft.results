namespace KRAFT.Results.WebApi.Features.Meets;

// The days a meet runs (DOMAIN.md § Upcoming flag and § Ongoing meet).
internal sealed record class MeetDays(DateOnly StartDate, DateOnly EndDate)
{
    // An unset end date is stored as 0001-01-01 or as the start date; both mean a one-day meet.
    internal DateOnly LastDay => EndDate > StartDate ? EndDate : StartDate;

    internal bool IsUpcomingOn(DateOnly today) => StartDate > today;

    internal bool IsOngoingOn(DateOnly today) => Contains(today);

    internal bool Contains(DateOnly day) => StartDate <= day && day <= LastDay;

    internal DateOnly Nearest(DateOnly day) => DateOnly.FromDayNumber(Math.Clamp(day.DayNumber, StartDate.DayNumber, LastDay.DayNumber));

    internal IReadOnlyList<DateOnly> ToList() => [.. Enumerable.Range(0, LastDay.DayNumber - StartDate.DayNumber + 1).Select(StartDate.AddDays)];
}
