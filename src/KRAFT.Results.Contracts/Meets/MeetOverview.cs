namespace KRAFT.Results.Contracts.Meets;

public sealed record class MeetOverview(
    IReadOnlyList<MeetSummary> Upcoming,
    IReadOnlyList<MeetSummary> LatestResults);
