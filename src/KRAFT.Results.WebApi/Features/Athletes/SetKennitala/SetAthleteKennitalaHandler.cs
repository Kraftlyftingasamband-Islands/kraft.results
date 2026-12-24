using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.SetKennitala;

internal sealed class SetAthleteKennitalaHandler(ResultsDbContext dbContext, IHttpContextService httpContextService)
{
    public async Task<Result<AthleteKennitala>> Handle(string slug, SetAthleteKennitalaCommand command, CancellationToken cancellationToken)
    {
        Athlete? athlete = await dbContext.Set<Athlete>()
            .FirstOrDefaultAsync(a => a.Slug == slug, cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        Result<KennitalaAccess> accessResult = await KennitalaAccess.ForAsync(dbContext, httpContextService, athlete.AthleteId, cancellationToken);

        if (accessResult.IsFailure)
        {
            return accessResult.Error;
        }

        KennitalaAccess access = accessResult.FromResult();
        Kennitala? kennitala = null;

        if (command.Kennitala is not null)
        {
            Result<Kennitala> kennitalaResult = Kennitala.Create(command.Kennitala);

            if (kennitalaResult.IsFailure)
            {
                return kennitalaResult.Error;
            }

            kennitala = kennitalaResult.FromResult();
        }

        if (athlete.Kennitala == kennitala)
        {
            return new AthleteKennitala(athlete.Kennitala?.Formatted);
        }

        if (athlete.Kennitala is not null && !access.IsGlobalAdmin)
        {
            return KennitalaErrors.OnlyGlobalAdminChanges;
        }

        Result result = await KennitalaWriteLock.RunAsync(
            dbContext,
            async () =>
            {
                if (kennitala is not null
                    && await dbContext.Set<Athlete>().AnyAsync(a => a.Kennitala == kennitala && a.AthleteId != athlete.AthleteId, cancellationToken))
                {
                    return KennitalaErrors.Taken;
                }

                Result setResult = athlete.SetKennitala(access.Caller, kennitala);

                if (setResult.IsFailure)
                {
                    return setResult;
                }

                await dbContext.SaveChangesAsync(cancellationToken);

                return Result.Success();
            },
            cancellationToken);

        if (result.IsFailure)
        {
            return result.Error;
        }

        return new AthleteKennitala(athlete.Kennitala?.Formatted);
    }
}
