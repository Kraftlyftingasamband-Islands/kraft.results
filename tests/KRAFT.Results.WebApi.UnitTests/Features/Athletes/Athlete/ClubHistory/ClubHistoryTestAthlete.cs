using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.UnitTests.Builders;
using KRAFT.Results.WebApi.UnitTests.Helpers;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.UnitTests.Features.Athletes.Athlete.ClubHistory;

internal static class ClubHistoryTestAthlete
{
    internal static WebApi.Features.Athletes.Athlete CreateAthlete(Club club, DateOnly joined)
    {
        WebApi.Features.Athletes.Athlete athlete = WebApi.Features.Athletes.Athlete.Create(
            new UserBuilder().Build(), "John", "Doe", "m", Country.Iceland, null, club, joined).FromResult();
        NumberEntries(athlete);
        return athlete;
    }

    // Stands in for the ids the database assigns, so entries can be addressed as in production.
    internal static ClubHistoryEntry Add(WebApi.Features.Athletes.Athlete athlete, Club club, DateOnly startDate, bool hasBoardExemption = false)
    {
        ClubHistoryEntry entry = athlete.AddClubHistoryEntry(new UserBuilder().Build(), club, startDate, hasBoardExemption).FromResult();
        NumberEntries(athlete);
        return entry;
    }

    internal static List<(int ClubId, DateOnly StartDate)> History(WebApi.Features.Athletes.Athlete athlete) =>
        athlete.ClubHistory
            .OrderBy(e => e.StartDate)
            .Select(e => (e.ClubId, e.StartDate))
            .ToList();

    private static void NumberEntries(WebApi.Features.Athletes.Athlete athlete)
    {
        int next = athlete.ClubHistory.Max(e => e.ClubHistoryEntryId) + 1;

        foreach (ClubHistoryEntry entry in athlete.ClubHistory.Where(e => e.ClubHistoryEntryId == 0))
        {
            ParticipationTestHelper.SetProperty(entry, nameof(ClubHistoryEntry.ClubHistoryEntryId), next++);
        }
    }
}
