using KRAFT.Results.Contracts.Athletes;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory.GetEntries;

internal sealed class GetAthleteClubHistoryEntriesHandler(ResultsDbContext dbContext)
{
    public async Task<List<AthleteClubHistoryEntryDetails>?> Handle(string slug, CancellationToken cancellationToken)
    {
        var athlete = await dbContext.Set<Athlete>()
            .AsNoTracking()
            .Where(a => a.Slug == slug)
            .Select(a => new
            {
                Entries = a.ClubHistory
                    .OrderByDescending(e => e.StartDate)
                    .Select(e => new
                    {
                        e.ClubHistoryEntryId,
                        e.ClubId,
                        e.Club.TitleFull,
                        e.Club.Slug,
                        e.Club.TitleShort,
                        e.Club.LogoImageFilename,
                        e.StartDate,
                        e.IsEstimated,
                        e.HasBoardExemption,
                        e.CreatedBy,
                        e.CreatedOn,
                        e.ChangedBy,
                        e.ChangedOn,
                        e.EnteredByClubBy,
                        e.EnteredByClubOn,
                        e.EnteredByClubPreviousStartDate,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (athlete is null)
        {
            return null;
        }

        // Same period rule as the public history, over every entry including future ones.
        return athlete.Entries
            .Select((e, i) => new AthleteClubHistoryEntryDetails(
                e.ClubHistoryEntryId,
                e.ClubId,
                e.TitleFull,
                e.Slug,
                e.TitleShort,
                e.LogoImageFilename,
                e.StartDate,
                e.IsEstimated,
                e.HasBoardExemption,
                e.StartDate.Year,
                i == 0 ? null : athlete.Entries[i - 1].StartDate.AddDays(-1).Year,
                e.CreatedBy,
                e.CreatedOn,
                e.ChangedBy,
                e.ChangedOn,
                ClubEntered(e.EnteredByClubBy, e.EnteredByClubOn, e.StartDate, e.EnteredByClubPreviousStartDate)))
            .ToList();
    }

    private static ClubEnteredStartDate? ClubEntered(string? enteredBy, DateTime? enteredOn, DateOnly startDate, DateOnly? previousStartDate) =>
        enteredBy is not null && enteredOn is DateTime on
            ? new ClubEnteredStartDate(enteredBy, on, startDate, previousStartDate)
            : null;
}
