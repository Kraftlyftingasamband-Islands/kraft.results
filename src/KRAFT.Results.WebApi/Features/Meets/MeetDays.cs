namespace KRAFT.Results.WebApi.Features.Meets;

// The days a meet runs (DOMAIN.md § Upcoming flag and § Ongoing meet).
internal sealed record class MeetDays(DateOnly StartDate, DateOnly EndDate)
{
    // An unset end date is stored as 0001-01-01 or as the start date; both mean a one-day meet.
    internal DateOnly LastDay => EndDate > StartDate ? EndDate : StartDate;

    internal bool IsUpcomingOn(DateOnly today) => StartDate > today;

    internal bool IsOngoingOn(DateOnly today) => StartDate <= today && today <= LastDay;
}
