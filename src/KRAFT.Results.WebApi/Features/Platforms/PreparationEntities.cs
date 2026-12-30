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

    // One lifter's records, held until the transaction ends. Every writer of both rows that locks takes the registration
    // first, so two changes of one lifter, and a change during the lifter's weigh-in, wait for each other and none is lost.
    // The participation is locked too: with shared locks two changes at once could each wait for the other to finish.
    internal static async Task<PreparationEntities> LockAsync(ResultsDbContext dbContext, int meetId, int athleteId, CancellationToken cancellationToken)
    {
        List<Nomination> registrations = await dbContext.Set<Nomination>()
            .FromSql($"SELECT * FROM dbo.Nominations WITH (UPDLOCK) WHERE MeetId = {meetId} AND AthleteId = {athleteId}")
            .ToListAsync(cancellationToken);

        List<Participation> participations = await dbContext.Set<Participation>()
            .FromSql($"SELECT * FROM dbo.Participations WITH (UPDLOCK) WHERE MeetId = {meetId} AND AthleteId = {athleteId}")
            .ToListAsync(cancellationToken);

        return new PreparationEntities(
            registrations.Where(n => n.IsActive).ToDictionary(n => n.AthleteId),
            participations.ToDictionary(p => p.AthleteId));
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

    // Each record keeps its own other settings.
    internal void ChangeRackSettings(int athleteId, RackSettingsChange change, string modifiedBy)
    {
        if (Registrations.GetValueOrDefault(athleteId) is Nomination registration)
        {
            registration.ChangeRackSettings(change.ApplyTo(registration.RackSettings));
        }

        if (Participations.GetValueOrDefault(athleteId) is Participation participation)
        {
            participation.ChangeRackSettings(change.ApplyTo(participation.RackSettings), modifiedBy);
        }
    }

    internal void ChangeRackSettings(int athleteId, LifterRackSettings settings, string modifiedBy)
    {
        Registrations.GetValueOrDefault(athleteId)?.ChangeRackSettings(settings);
        Participations.GetValueOrDefault(athleteId)?.ChangeRackSettings(settings, modifiedBy);
    }
}
