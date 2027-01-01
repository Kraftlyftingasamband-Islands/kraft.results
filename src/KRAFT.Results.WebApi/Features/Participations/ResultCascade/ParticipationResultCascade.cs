using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.Features.TeamCompetition;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal sealed class ParticipationResultCascade(
    ResultsDbContext dbContext,
    RecordSlotResolver recordSlotResolver,
    RecordComputationChannel recordComputationChannel,
    ILogger<ParticipationResultCascade> logger)
{
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly RecordSlotResolver _recordSlotResolver = recordSlotResolver;
    private readonly RecordComputationChannel _recordComputationChannel = recordComputationChannel;
    private readonly ILogger<ParticipationResultCascade> _logger = logger;

    internal async Task<ResultInputs> ResolveInputsAsync(int meetId, int athleteId, CancellationToken cancellationToken)
    {
        Meet meet = await _dbContext.Set<Meet>()
            .AsNoTracking()
            .SingleAsync(m => m.MeetId == meetId, cancellationToken);

        Athlete athlete = await _dbContext.Set<Athlete>()
            .AsNoTracking()
            .Include(a => a.Bans)
            .SingleAsync(a => a.AthleteId == athleteId, cancellationToken);

        return InputsFor(athlete, meet);
    }

    internal async Task RunAsync(CascadeScope scope, CancellationToken cancellationToken)
    {
        List<Participation> scoped = await LoadScopedParticipationsAsync(scope, cancellationToken);

        foreach (Participation participation in scoped.Where(p => p.Attempts.Count > 0))
        {
            participation.ApplyResultInputs(InputsFor(participation.Athlete, participation.Meet));
        }

        if (scope is CascadeScope.MeetScope { ClearRankings: true })
        {
            foreach (Participation participation in scoped)
            {
                participation.AssignRanking(new Ranking(0, null));
            }
        }
        else
        {
            HashSet<(int MeetId, int WeightCategoryId)> rankedCombined = [];

            foreach (RankingGroup group in AffectedGroups(scope, scoped))
            {
                if (await RankGroupAsync(group, rankedCombined, cancellationToken))
                {
                    rankedCombined.Add((group.MeetId, group.WeightCategoryId));
                }
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        IReadOnlyCollection<SlotKey> participationSlots = await _recordSlotResolver.ResolveAffectedSlotsAsync(
            scoped.Select(p => p.ParticipationId).ToList(),
            cancellationToken);

        HashSet<SlotKey> slots = [.. participationSlots];

        if (scope is CascadeScope.VacatedScope vacated)
        {
            slots.UnionWith(vacated.RevokedSlots);
        }

        if (scope is CascadeScope.ParticipationScope participationScope)
        {
            slots.UnionWith(participationScope.RevokedSlots);
        }

        _logger.LogInformation(
            "Result cascade for {Scope} updated {ParticipationCount} participations and enqueued {SlotCount} record slots",
            scope,
            scoped.Count,
            slots.Count);

        await _recordComputationChannel.WriteAsync(slots, cancellationToken);
    }

    private static ResultInputs InputsFor(Athlete athlete, Meet meet) =>
        new(athlete.HasActiveBan(DateOnly.FromDateTime(meet.StartDate)), meet.Category.GetDisciplines());

    private static IEnumerable<RankingGroup> AffectedGroups(CascadeScope scope, List<Participation> scoped)
    {
        IEnumerable<RankingGroup> groups = scoped
            .Select(p => new RankingGroup(p.MeetId, p.WeightCategoryId, p.AgeCategoryId));

        if (scope is CascadeScope.VacatedScope vacated)
        {
            groups = groups.Append(vacated.Group);
        }

        if (scope is CascadeScope.ParticipationScope { Vacating: not null } participationScope)
        {
            groups = groups.Append(participationScope.Vacating);
        }

        return groups.Distinct();
    }

    private static void RankGroup(List<Participation> groupParticipations, IReadOnlyList<Discipline> requiredDisciplines)
    {
        List<Participation> ranked = groupParticipations
            .Where(p => p.Total > 0)
            .Where(p => !p.Disqualified)
            .OrderByPlace(
                p => p.Total,
                p => p.Weight.Value,
                p => p.LotNo,
                p => p.TotalCompletedAt(requiredDisciplines))
            .ToList();

        int place = 1;

        foreach (Participation participation in ranked)
        {
            participation.AssignRanking(new Ranking(place, TeamPointScale.PointsFor(place)));
            place++;
        }

        foreach (Participation participation in groupParticipations.Where(p => p.Total == 0 || p.Disqualified))
        {
            participation.AssignRanking(new Ranking(0, TeamPointScale.PointsFor(0)));
        }
    }

    private async Task<List<Participation>> LoadScopedParticipationsAsync(
        CascadeScope scope,
        CancellationToken cancellationToken)
    {
        IQueryable<Participation> query = _dbContext.Set<Participation>()
            .Include(p => p.Attempts)
            .Include(p => p.Meet)
            .Include(p => p.Athlete)
                .ThenInclude(a => a.Bans)
            .AsSingleQuery();

        switch (scope)
        {
            case CascadeScope.ParticipationScope participationScope:
                query = query.Where(p => p.ParticipationId == participationScope.ParticipationId);
                break;
            case CascadeScope.MeetScope meetScope:
                query = query.Where(p => p.MeetId == meetScope.MeetId);
                break;
            case CascadeScope.AthleteScope athleteScope:
                query = query
                    .Where(p => p.AthleteId == athleteScope.AthleteId)
                    .Where(p => p.Attempts.Any());

                if (athleteScope.From is DateOnly fromDate)
                {
                    DateTime from = fromDate.ToDateTime(TimeOnly.MinValue);
                    query = query.Where(p => p.Meet.StartDate >= from);
                }

                // The last date has no day after it, and no meet starts later.
                if (athleteScope.To is DateOnly toDate && toDate < DateOnly.MaxValue)
                {
                    DateTime toExclusive = toDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
                    query = query.Where(p => p.Meet.StartDate < toExclusive);
                }

                break;
            case CascadeScope.VacatedScope:
                return [];
            default:
                throw new InvalidOperationException($"Unknown cascade scope {scope.GetType().Name}.");
        }

        return await query.ToListAsync(cancellationToken);
    }

    private async Task<bool> RankGroupAsync(
        RankingGroup group,
        HashSet<(int MeetId, int WeightCategoryId)> rankedCombined,
        CancellationToken cancellationToken)
    {
        (bool CalcPlaces, int ResultModeId, MeetCategory Category) meet = await _dbContext.Set<Meet>()
            .Where(m => m.MeetId == group.MeetId)
            .Select(m => new ValueTuple<bool, int, MeetCategory>(m.CalcPlaces, m.ResultModeId, m.Category))
            .SingleOrDefaultAsync(cancellationToken);

        if (!meet.CalcPlaces)
        {
            return false;
        }

        bool combined = meet.ResultModeId == (int)ResultMode.AgeCategoriesAndOpen;

        if (combined && rankedCombined.Contains((group.MeetId, group.WeightCategoryId)))
        {
            return false;
        }

        IQueryable<Participation> query = _dbContext.Set<Participation>()
            .Include(p => p.Attempts)
            .Where(p => p.MeetId == group.MeetId)
            .Where(p => p.WeightCategoryId == group.WeightCategoryId);

        if (!combined)
        {
            query = query.Where(p => p.AgeCategoryId == group.AgeCategoryId);
        }

        RankGroup(await query.ToListAsync(cancellationToken), meet.Category.GetDisciplines());

        return combined;
    }
}
