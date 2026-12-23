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
}
