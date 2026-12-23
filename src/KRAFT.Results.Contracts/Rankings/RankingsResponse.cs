namespace KRAFT.Results.Contracts.Rankings;

/// <param name="Year">The year the ranking covers, or null for all years.</param>
public sealed record class RankingsResponse(PagedResponse<RankingEntry> Entries, int? Year);
