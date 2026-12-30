using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.GetWeighIn;

// The weigh-in state of a meet's lifters, for those MeetOperatorAccess admits. No anonymous read returns requested
// weights.
internal sealed class GetMeetWeighInHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result<MeetWeighIn>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        IReadOnlyList<Discipline> contested = meet.Meet.Category.GetDisciplines();

        PlatformStart start = await PlatformStart.LoadAsync(dbContext, meet, cancellationToken);
        bool isOngoing = meet.Meet.Days.IsOngoingOn(DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime));

        GroupedLifters lifters = await PreparationLifters.ReadGroupedAsync(dbContext, meet.MeetId, cancellationToken);

        List<WeighedRow> weighed = await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meet.MeetId)
            .Select(p => new WeighedRow(
                p.AthleteId,
                p.ParticipationId,
                p.Weight,
                p.RequestedWeights.Where(r => r.Round == PlatformStart.OpeningRound).Select(r => new Opener(r.Discipline, r.Weight)).ToList(),
                p.Attempts.Where(a => a.Round == PlatformStart.OpeningRound).Select(a => a.Discipline).ToList()))
            .ToListAsync(cancellationToken);

        Dictionary<int, string> registeredClassByAthlete = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meet.MeetId)
            .Join(dbContext.Set<WeightCategory>(), n => n.WeightCategoryId, w => w.WeightCategoryId, (n, w) => new { n.AthleteId, w.Title })
            .ToDictionaryAsync(r => r.AthleteId, r => r.Title, cancellationToken);

        Dictionary<int, WeighedRow> weighedByAthlete = weighed.ToDictionary(w => w.AthleteId);

        WeighInLifter ToLifter(PreparationLifterRow lifter)
        {
            WeighedRow? row = weighedByAthlete.GetValueOrDefault(lifter.AthleteId);
            List<Opener> openers = row is null ? [] : [.. row.Openers.Where(o => contested.Contains(o.Discipline)).OrderBy(o => o.Discipline)];

            return new WeighInLifter(
                lifter.Slug,
                lifter.Name,
                lifter.LotNo,
                lifter.Class.Label,
                registeredClassByAthlete.GetValueOrDefault(lifter.AthleteId),
                row?.ParticipationId,
                row?.BodyWeight.Value,
                openers,
                start.LockedOpeners(lifter.LiftingGroupId, openers.Select(o => o.Discipline), row?.Lifted ?? []),
                isOngoing ? start.StartedPlatform(lifter.LiftingGroupId) : null);
        }

        List<WeighInLifter> ToLifters(IEnumerable<PreparationLifterRow> rows) =>
            [.. rows.Select(ToLifter)];

        return new MeetWeighIn(
            meet.Meet.Title,
            contested,
            [.. lifters.Groups.Select(g => new WeighInGroup(g.GroupId, g.Number, ToLifters(g.Lifters)))],
            ToLifters(lifters.Unplaced));
    }

    private sealed record class WeighedRow(int AthleteId, int ParticipationId, BodyWeight BodyWeight, List<Opener> Openers, List<Discipline> Lifted);
}
