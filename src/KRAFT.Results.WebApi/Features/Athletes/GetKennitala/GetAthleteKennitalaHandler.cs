using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.GetKennitala;

internal sealed class GetAthleteKennitalaHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result<AthleteKennitala>> Handle(string slug, CancellationToken cancellationToken)
    {
        Athlete? athlete = await dbContext.Set<Athlete>()
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Slug == slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        Result<KennitalaAccess> access = await KennitalaAccess.ForAsync(dbContext, httpContextService, athlete.AthleteId, cancellationToken);

        if (access.IsFailure)
        {
            return access.Error;
        }

        return new AthleteKennitala(athlete.Kennitala?.Formatted);
    }
}
