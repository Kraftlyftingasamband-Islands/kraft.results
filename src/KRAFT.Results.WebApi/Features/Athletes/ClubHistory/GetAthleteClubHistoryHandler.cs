using KRAFT.Results.Contracts.Athletes;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal sealed class GetAthleteClubHistoryHandler(ResultsDbContext dbContext)
{
    public async Task<List<AthleteClubHistoryEntry>?> Handle(string slug, CancellationToken cancellationToken)
    {
        DateOnly today = CurrentClub.Today();

        var athlete = await dbContext.Set<Athlete>()
            .AsNoTracking()
            .Where(a => a.Slug == slug)
            .Select(a => new
            {
                Entries = a.ClubHistory
                    .Where(e => e.StartDate <= today)
                    .OrderByDescending(e => e.StartDate)
                    .Select(e => new
                    {
                        e.StartDate,
                        e.Club.TitleFull,
                        e.Club.Slug,
                        e.Club.TitleShort,
                        e.Club.LogoImageFilename,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (athlete is null)
        {
            return null;
        }

        // An entry lasts until the day before the next newer entry starts; the current one is still open.
        return athlete.Entries
            .Select((e, i) => new AthleteClubHistoryEntry(
                e.TitleFull,
                e.Slug,
                e.TitleShort,
                e.LogoImageFilename,
                e.StartDate.Year,
                i == 0 ? null : athlete.Entries[i - 1].StartDate.AddDays(-1).Year))
            .ToList();
    }
}
