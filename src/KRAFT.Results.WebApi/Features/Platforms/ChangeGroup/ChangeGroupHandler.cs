using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeGroup;

// Moves a group to another platform or part of the day.
internal sealed class ChangeGroupHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, int groupId, ChangeGroupCommand command, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(command.DayPart))
        {
            return PreparationErrors.DayPartUnknown;
        }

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
                LiftingGroup? group = await dbContext.Set<LiftingGroup>()
                    .FirstOrDefaultAsync(g => g.LiftingGroupId == groupId && g.MeetId == meet.MeetId, cancellationToken);

                if (group is null)
                {
                    return PreparationErrors.GroupNotFound;
                }

                if (!await dbContext.Set<Platform>().AnyAsync(p => p.PlatformId == command.PlatformId && p.MeetId == meet.MeetId, cancellationToken))
                {
                    return PreparationErrors.PlatformNotFound;
                }

                group.MoveTo(command.PlatformId, command.DayPart);
                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
