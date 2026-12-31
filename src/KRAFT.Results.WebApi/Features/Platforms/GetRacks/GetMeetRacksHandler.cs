using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.GetRacks;

// The rack settings of a meet's lifters, for those MeetOperatorAccess admits; no anonymous read returns them.
internal sealed class GetMeetRacksHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result<MeetRacks>> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();
        GroupedLifters lifters = await PreparationLifters.ReadGroupedAsync(dbContext, meet.MeetId, cancellationToken);

        Dictionary<int, RackSettings> weighed = await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meet.MeetId)
            .Select(p => new
            {
                p.AthleteId,
                Settings = new RackSettings(p.SquatRackHeight, p.SquatRackPosition, p.SquatNote, p.BenchRackHeight, p.BenchSafetyHeight, p.BenchBlocksCm, p.BenchNote, p.BenchLiftOff),
            })
            .ToDictionaryAsync(p => p.AthleteId, p => p.Settings, cancellationToken);

        Dictionary<int, RackSettings> registered = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meet.MeetId)
            .Select(n => new
            {
                n.AthleteId,
                Settings = new RackSettings(n.SquatRackHeight, n.SquatRackPosition, n.SquatNote, n.BenchRackHeight, n.BenchSafetyHeight, n.BenchBlocksCm, n.BenchNote, n.BenchLiftOff),
            })
            .ToDictionaryAsync(n => n.AthleteId, n => n.Settings, cancellationToken);

        List<RackLifter> ToLifters(IEnumerable<PreparationLifterRow> rows) =>
            rows
                .Select(l => new RackLifter(
                    l.Slug,
                    l.Name,
                    l.LotNo,
                    l.Class.Label,
                    weighed.ContainsKey(l.AthleteId),
                    weighed.GetValueOrDefault(l.AthleteId) ?? registered.GetValueOrDefault(l.AthleteId) ?? RackSettings.None))
                .ToList();

        return new MeetRacks(
            meet.Meet.Title,
            meet.Meet.Category.GetDisciplines(),
            [.. lifters.Groups.Select(g => new RackGroup(g.GroupId, g.Number, g.PlatformNumber, ToLifters(g.Lifters)))],
            ToLifters(lifters.Unplaced));
    }
}
