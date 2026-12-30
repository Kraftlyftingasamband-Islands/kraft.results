using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeGroup;

// Moves a group to another platform or session (DOMAIN.md § Groups and platforms).
internal sealed class ChangeGroupHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, int groupId, ChangeGroupCommand command, CancellationToken cancellationToken)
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
                MeetSessions sessions = await MeetSessions.LoadAsync(dbContext, meet.MeetId, cancellationToken);

                if (sessions.FindGroup(groupId) is not LiftingGroup group)
                {
                    return PreparationErrors.GroupNotFound;
                }

                if (!await dbContext.Set<Platform>().AnyAsync(p => p.PlatformId == command.PlatformId && p.MeetId == meet.MeetId, cancellationToken))
                {
                    return PreparationErrors.PlatformNotFound;
                }

                Result moved = sessions.MoveGroup(group, command.PlatformId, command.SessionId);

                if (moved.IsFailure)
                {
                    return moved;
                }

                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
