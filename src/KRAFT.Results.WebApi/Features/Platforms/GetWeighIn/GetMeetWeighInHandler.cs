using System.Globalization;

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

// The weigh-in state of a meet's lifters, for those MeetOperatorAccess admits. Requested weights and rack settings are
// read here only; no anonymous read returns them.
internal sealed class GetMeetWeighInHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    private const short OpeningRound = 1;

    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    public async Task<Result<MeetWeighIn>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        IReadOnlyList<Discipline> contested = meet.Meet.Category.GetDisciplines();

        List<PreparationLifterRow> lifters = await PreparationLifters.ReadAsync(dbContext, meet.MeetId, cancellationToken);

        List<WeighedRow> weighed = await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meet.MeetId)
            .Select(p => new WeighedRow(
                p.AthleteId,
                p.ParticipationId,
                p.Weight,
                new RackSettings(p.SquatRackHeight, p.SquatRackPosition, p.SquatNote, p.BenchRackHeight, p.BenchSafetyHeight, p.BenchBlocksCm, p.BenchNote, p.BenchLiftOff),
                p.RequestedWeights.Where(r => r.Round == OpeningRound).Select(r => new Opener(r.Discipline, r.Weight)).ToList()))
            .ToListAsync(cancellationToken);

        Dictionary<int, RegisteredRow> registeredByAthlete = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meet.MeetId)
            .Join(dbContext.Set<WeightCategory>(), n => n.WeightCategoryId, w => w.WeightCategoryId, (n, w) => new RegisteredRow(
                n.AthleteId,
                w.Title,
                new RackSettings(n.SquatRackHeight, n.SquatRackPosition, n.SquatNote, n.BenchRackHeight, n.BenchSafetyHeight, n.BenchBlocksCm, n.BenchNote, n.BenchLiftOff)))
            .ToDictionaryAsync(r => r.AthleteId, cancellationToken);

        List<LiftingGroup> groups = await dbContext.Set<LiftingGroup>()
            .AsNoTracking()
            .Where(g => g.MeetId == meet.MeetId)
            .OrderBy(g => g.Number)
            .ToListAsync(cancellationToken);

        Dictionary<int, WeighedRow> weighedByAthlete = weighed.ToDictionary(w => w.AthleteId);
        HashSet<int> groupIds = [.. groups.Select(g => g.LiftingGroupId)];

        List<WeighInLifter> InOrder(IEnumerable<PreparationLifterRow> rows) =>
            rows
                .OrderBy(l => l.LotNo is null)
                .ThenBy(l => l.LotNo)
                .ThenBy(l => l.Name, IcelandicOrder)
                .Select(l => ToLifter(l, weighedByAthlete.GetValueOrDefault(l.AthleteId), registeredByAthlete.GetValueOrDefault(l.AthleteId), contested))
                .ToList();

        return new MeetWeighIn(
            meet.Meet.Title,
            contested,
            [.. groups.Select(g => new WeighInGroup(g.LiftingGroupId, g.Number, InOrder(lifters.Where(l => l.LiftingGroupId == g.LiftingGroupId))))],
            InOrder(lifters.Where(l => l.LiftingGroupId is not int id || !groupIds.Contains(id))));
    }

    private static WeighInLifter ToLifter(PreparationLifterRow lifter, WeighedRow? weighed, RegisteredRow? registered, IReadOnlyList<Discipline> contested) =>
        new(
            lifter.Slug,
            lifter.Name,
            lifter.LotNo,
            lifter.Class.Label,
            registered?.WeightClass,
            weighed?.ParticipationId,
            weighed?.BodyWeight.Value,
            weighed is null ? [] : [.. weighed.Openers.Where(o => contested.Contains(o.Discipline)).OrderBy(o => o.Discipline)],
            weighed?.Settings ?? registered?.Settings ?? RackSettings.None);

    private sealed record class RegisteredRow(int AthleteId, string WeightClass, RackSettings Settings);

    private sealed record class WeighedRow(int AthleteId, int ParticipationId, BodyWeight BodyWeight, RackSettings Settings, List<Opener> Openers);
}
