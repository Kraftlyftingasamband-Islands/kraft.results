using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.AddGroup;

// "Bæta við holli": an empty group after the meet's last one, in the first part of the day.
internal sealed class AddGroupHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result<int>> Handle(string slug, AddGroupCommand command, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        LiftingGroup? created = null;

        Result result = await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                if (!await dbContext.Set<Platform>().AnyAsync(p => p.PlatformId == command.PlatformId && p.MeetId == meet.MeetId, cancellationToken))
                {
                    return PreparationErrors.PlatformNotFound;
                }

                int last = await dbContext.Set<LiftingGroup>()
                    .Where(g => g.MeetId == meet.MeetId)
                    .MaxAsync(g => (int?)g.Number, cancellationToken) ?? 0;

                created = LiftingGroup.Create(meet.MeetId, command.PlatformId, last + 1);
                dbContext.Set<LiftingGroup>().Add(created);
                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);

        return result.IsFailure ? result.Error : created!.LiftingGroupId;
    }
}
