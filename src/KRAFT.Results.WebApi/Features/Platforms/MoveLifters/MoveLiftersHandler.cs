using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.MoveLifters;

// "Færa": moves a class or one lifter to another group, or out of every group.
internal sealed class MoveLiftersHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, MoveLiftersCommand command, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        List<string> slugs = [.. command.AthleteSlugs.Distinct(StringComparer.Ordinal)];

        if (slugs.Count == 0)
        {
            return PreparationErrors.LifterNotFound;
        }

        List<int> athleteIds = await dbContext.Set<Athlete>()
            .Where(a => slugs.Contains(a.Slug))
            .Select(a => a.AthleteId)
            .ToListAsync(cancellationToken);

        if (athleteIds.Count != slugs.Count)
        {
            return PreparationErrors.LifterNotFound;
        }

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            async () =>
            {
                if (command.GroupId is int groupId
                    && !await dbContext.Set<LiftingGroup>().AnyAsync(g => g.LiftingGroupId == groupId && g.MeetId == meet.MeetId, cancellationToken))
                {
                    return PreparationErrors.GroupNotFound;
                }

                PreparationEntities entities = await PreparationEntities.LoadAsync(dbContext, meet.MeetId, athleteIds, cancellationToken);

                if (!athleteIds.All(entities.Holds))
                {
                    return PreparationErrors.LifterNotFound;
                }

                foreach (int athleteId in athleteIds)
                {
                    entities.PlaceIn(athleteId, command.GroupId);
                }

                await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                return Result.Success();
            },
            cancellationToken);
    }
}
