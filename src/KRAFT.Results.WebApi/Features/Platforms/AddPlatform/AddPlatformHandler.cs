using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.AddPlatform;

// "Bæta við palli": a platform after the meet's last one.
internal sealed class AddPlatformHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result<int>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        Platform? created = null;

        Result result = await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                int last = await dbContext.Set<Platform>()
                    .Where(p => p.MeetId == meet.MeetId)
                    .MaxAsync(p => (int?)p.Number, cancellationToken) ?? 0;

                created = Platform.Create(meet.MeetId, last + 1);
                dbContext.Set<Platform>().Add(created);
                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);

        return result.IsFailure ? result.Error : created!.PlatformId;
    }
}
