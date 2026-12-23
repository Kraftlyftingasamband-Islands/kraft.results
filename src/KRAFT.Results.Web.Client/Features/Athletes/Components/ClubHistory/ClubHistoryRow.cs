using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.ClubHistory;

// Detail is the admin line under the club (exact start date and marks); visitors see years only.
public sealed record ClubHistoryRow(
    string Club,
    string? ClubSlug,
    string? ClubShortTitle,
    string? ClubLogoImageFilename,
    int StartYear,
    int? EndYear,
    string? Detail = null,
    AthleteClubHistoryEntryDetails? Entry = null)
{
    internal string Period =>
        EndYear switch
        {
            null => $"{StartYear}–",
            int endYear when endYear == StartYear => $"{StartYear}",
            int endYear => $"{StartYear}–{endYear}",
        };

    internal static ClubHistoryRow For(AthleteClubHistoryEntry entry) =>
        new(entry.Club, entry.ClubSlug, entry.ClubShortTitle, entry.ClubLogoImageFilename, entry.StartYear, entry.EndYear);

    internal static ClubHistoryRow For(AthleteClubHistoryEntryDetails entry) =>
        new(
            entry.Club,
            entry.ClubSlug,
            entry.ClubShortTitle,
            entry.ClubLogoImageFilename,
            entry.StartYear,
            entry.EndYear,
            DetailOf(entry),
            entry);

    private static string DetailOf(AthleteClubHistoryEntryDetails entry)
    {
        string detail = $"Frá {DisplayFormat.Date(entry.StartDate)}";

        if (entry.IsEstimated)
        {
            detail += " (áætlað)";
        }

        if (entry.HasBoardExemption)
        {
            detail += " · Undanþága stjórnar";
        }

        return detail;
    }
}
