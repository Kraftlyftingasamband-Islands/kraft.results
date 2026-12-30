using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.RemoveGroup;

// Removes an empty group, and its session when no group is left there; the groups after it move up one number.
internal sealed class RemoveGroupHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, int groupId, CancellationToken cancellationToken)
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

                bool hasLifters = await dbContext.ActiveNominations().AnyAsync(n => n.LiftingGroupId == groupId, cancellationToken)
                    || await dbContext.Set<Participation>().AnyAsync(p => p.LiftingGroupId == groupId, cancellationToken);

                if (hasLifters)
                {
                    return PreparationErrors.GroupNotEmpty;
                }

                // A withdrawn registration has left its group already; this keeps an old row from blocking the removal.
                await dbContext.Set<Nomination>()
                    .Where(n => n.LiftingGroupId == groupId)
                    .ExecuteUpdateAsync(n => n.SetProperty(x => x.LiftingGroupId, (int?)null), cancellationToken);

                sessions.RemoveGroup(group);
                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
