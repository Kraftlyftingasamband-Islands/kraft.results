using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.RemovePlatform;

// Removes a platform without groups; the platforms after it move up one number.
internal sealed class RemovePlatformHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, int platformId, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                List<Platform> platforms = await dbContext.Set<Platform>()
                    .Where(p => p.MeetId == meet.MeetId)
                    .OrderBy(p => p.Number)
                    .ToListAsync(cancellationToken);

                Platform? platform = platforms.FirstOrDefault(p => p.PlatformId == platformId);

                if (platform is null)
                {
                    return PreparationErrors.PlatformNotFound;
                }

                if (await dbContext.Set<LiftingGroup>().AnyAsync(g => g.PlatformId == platformId, cancellationToken))
                {
                    return PreparationErrors.PlatformNotEmpty;
                }

                dbContext.Set<Platform>().Remove(platform);
                platforms.Remove(platform);

                for (int i = 0; i < platforms.Count; i++)
                {
                    platforms[i].Renumber(i + 1);
                }

                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
