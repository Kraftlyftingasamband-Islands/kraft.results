using KRAFT.Results.WebApi.Features.Records.ComputeRecords;

namespace KRAFT.Results.WebApi.Features.Participations.ResultCascade;

internal abstract record class CascadeScope
{
    private CascadeScope()
    {
    }

    internal static ParticipationScope Participation(int id) => new ParticipationScope(id);

    internal static CascadeScope Meet(int id, bool clearRankings = false) => new MeetScope(id, clearRankings);

    internal static CascadeScope Athlete(int id) => new AthleteScope(id, null, null);

    internal static CascadeScope Athlete(int id, DateOnly from, DateOnly to) => new AthleteScope(id, from, to);

    internal static CascadeScope Vacated(RankingGroup group, IReadOnlyCollection<SlotKey> revokedSlots) =>
        new VacatedScope(group, revokedSlots);

    internal sealed record class ParticipationScope(int ParticipationId, RankingGroup? Vacating = null) : CascadeScope
    {
        internal IReadOnlyCollection<SlotKey> RevokedSlots { get; init; } = [];

        internal ParticipationScope AlsoVacating(RankingGroup group) => this with { Vacating = group };

        internal ParticipationScope AlsoRevoking(IReadOnlyCollection<SlotKey> slots) => this with { RevokedSlots = slots };
    }

    internal sealed record class MeetScope(int MeetId, bool ClearRankings) : CascadeScope;

    internal sealed record class AthleteScope(int AthleteId, DateOnly? From, DateOnly? To) : CascadeScope;

    internal sealed record class VacatedScope(RankingGroup Group, IReadOnlyCollection<SlotKey> RevokedSlots) : CascadeScope;
}
