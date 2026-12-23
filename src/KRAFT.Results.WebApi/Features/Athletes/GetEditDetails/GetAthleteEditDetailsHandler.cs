using KRAFT.Results.Contracts.Athletes;

using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.GetEditDetails;

internal sealed class GetAthleteEditDetailsHandler(ResultsDbContext dbContext)
{
    public Task<AthleteEditDetails?> Handle(string slug, CancellationToken cancellationToken) =>
        dbContext.Set<Athlete>()
            .Where(x => x.Slug == slug)
            .WithCurrentClub(CurrentClub.Today())
            .Select(x => new AthleteEditDetails(
                x.Athlete.Firstname,
                x.Athlete.Lastname,
                x.Athlete.DateOfBirth,
                x.Athlete.Gender.Value,
                x.Athlete.Country.Value,
                x.Club != null ? (int?)x.Club.ClubId : null))
            .FirstOrDefaultAsync(cancellationToken);
}
