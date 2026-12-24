namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

// A snapshot of an athlete's club history: the club on a day is the club of the latest entry starting on or
// before it (DOMAIN.md § Club history).
internal sealed class ClubTimeline
{
    private readonly List<(DateOnly StartDate, int ClubId)> _entries;

    private ClubTimeline(List<(DateOnly StartDate, int ClubId)> entries)
    {
        _entries = entries;
    }

    internal static ClubTimeline Of(IEnumerable<ClubHistoryEntry> entries) =>
        new(entries
            .Select(e => (e.StartDate, e.ClubId))
            .OrderByDescending(e => e.StartDate)
            .ToList());

    internal int? ClubIdOn(DateOnly day) =>
        _entries
            .Where(e => e.StartDate <= day)
            .Select(e => (int?)e.ClubId)
            .FirstOrDefault();

    // A club admin's athlete must be in the club they administer today and at every later recorded date
    // (DOMAIN.md § Club admin).
    internal bool StaysIn(int clubId, DateOnly today) =>
        ClubIdOn(today) == clubId
        && _entries.Where(e => e.StartDate > today).All(e => e.ClubId == clubId);

    internal DateOnly? NextSwitchAfter(DateOnly today) =>
        _entries
            .Where(e => e.StartDate > today)
            .Select(e => (DateOnly?)e.StartDate)
            .LastOrDefault();
}
