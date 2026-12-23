namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

internal sealed record ClubHistoryMigrationEntry(int ClubId, DateOnly StartDate, bool IsEstimated, bool HasBoardExemption);
