using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The tracked records that hold the given lifters' lot numbers, groups and rack settings, for a change to both.
internal sealed record class PreparationEntities(Dictionary<int, Nomination> Registrations, Dictionary<int, Participation> Participations)
{
    internal IEnumerable<int> AthleteIds => Registrations.Keys.Union(Participations.Keys).Order();

    internal static async Task<PreparationEntities> LoadAsync(ResultsDbContext dbContext, int meetId, IReadOnlyCollection<int>? athleteIds, CancellationToken cancellationToken)
    {
        IQueryable<Nomination> registrations = dbContext.ActiveNominations().Where(n => n.MeetId == meetId);
        IQueryable<Participation> participations = dbContext.Set<Participation>().Where(p => p.MeetId == meetId);

        if (athleteIds is not null)
        {
            registrations = registrations.Where(n => athleteIds.Contains(n.AthleteId));
            participations = participations.Where(p => athleteIds.Contains(p.AthleteId));
        }

        return new PreparationEntities(
            await registrations.ToDictionaryAsync(n => n.AthleteId, cancellationToken),
            await participations.ToDictionaryAsync(p => p.AthleteId, cancellationToken));
    }

    internal bool Holds(int athleteId) => Registrations.ContainsKey(athleteId) || Participations.ContainsKey(athleteId);

    internal void PlaceIn(int athleteId, int? liftingGroupId)
    {
        Registrations.GetValueOrDefault(athleteId)?.PlaceIn(liftingGroupId);
        Participations.GetValueOrDefault(athleteId)?.PlaceIn(liftingGroupId);
    }

    internal void AssignLot(int athleteId, LotNumber? lot)
    {
        Registrations.GetValueOrDefault(athleteId)?.AssignLot(lot);
        Participations.GetValueOrDefault(athleteId)?.AssignLot(lot);
    }

    internal void ChangeRackSettings(int athleteId, LifterRackSettings settings, string modifiedBy)
    {
        Registrations.GetValueOrDefault(athleteId)?.ChangeRackSettings(settings);
        Participations.GetValueOrDefault(athleteId)?.ChangeRackSettings(settings, modifiedBy);
    }
}
