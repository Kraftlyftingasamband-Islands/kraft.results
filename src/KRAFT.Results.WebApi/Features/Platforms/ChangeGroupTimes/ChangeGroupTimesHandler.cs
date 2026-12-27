using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeGroupTimes;

// Saves the times that differ from the stored ones (DOMAIN.md § Schedule). Only a changed start of the first group of a
// platform's part of the day reaches further: the part's other times move with it, and empty times get suggestions.
internal sealed class ChangeGroupTimesHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, int groupId, ChangeGroupTimesCommand command, CancellationToken cancellationToken)
    {
        if (command.WeighInFrom > command.WeighInTo || command.EquipmentCheckFrom > command.EquipmentCheckTo)
        {
            return PreparationErrors.TimesReversed;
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
            () => ChangeAsync(meet, groupId, command, cancellationToken),
            cancellationToken);
    }

    private async Task<Result> ChangeAsync(PreparationMeet meet, int groupId, ChangeGroupTimesCommand command, CancellationToken cancellationToken)
    {
        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .Where(g => g.MeetId == meet.MeetId)
            .ToListAsync(cancellationToken);

        LiftingGroup? group = groups.FirstOrDefault(g => g.LiftingGroupId == groupId);

        if (group is null)
        {
            return PreparationErrors.GroupNotFound;
        }

        GroupTimes stored = group.Times;
        List<PreparationLifterRow> lifters = await PreparationLifters.ReadAsync(dbContext, meet.MeetId, cancellationToken);
        MeetTimetable timetable = meet.Timetable(groups, lifters);

        if (command.StartsAt != stored.StartsAt)
        {
            if (command.StartsAt is DateTime startsAt && timetable.IsFirstOfItsPart(group))
            {
                timetable.MoveFirstStart(group, startsAt);
            }
            else
            {
                group.StartAt(command.StartsAt);
            }
        }

        if (command.WeighInFrom != stored.WeighInFrom || command.WeighInTo != stored.WeighInTo)
        {
            group.WeighIn(command.WeighInFrom, command.WeighInTo);
        }

        if (command.EquipmentCheckFrom != stored.EquipmentCheckFrom || command.EquipmentCheckTo != stored.EquipmentCheckTo)
        {
            group.CheckEquipment(command.EquipmentCheckFrom, command.EquipmentCheckTo);
        }

        await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
