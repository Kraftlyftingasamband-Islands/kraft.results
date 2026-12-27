using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Participations;

// The weight a lifter asks for in one round of a lift before it is judged (DOMAIN.md § Requested weight). Kept apart from
// Attempt, which holds judged lifts only (docs/adr/0009-requested-weights-stored-apart-from-attempts.md).
internal sealed class RequestedWeight
{
    // For EF Core
    private RequestedWeight()
    {
    }

    public int RequestedWeightId { get; private set; }

    public int ParticipationId { get; private set; }

    public Discipline Discipline { get; private set; }

    public short Round { get; private set; }

    public decimal Weight { get; private set; }

    public DateTime CreatedOn { get; private set; }

    public string CreatedBy { get; private set; } = null!;

    public DateTime ModifiedOn { get; private set; }

    public string ModifiedBy { get; private set; } = null!;

    internal static RequestedWeight Create(Discipline discipline, short round, decimal weight, string createdBy, DateTime now) =>
        new()
        {
            Discipline = discipline,
            Round = round,
            Weight = weight,
            CreatedBy = createdBy,
            CreatedOn = now,
            ModifiedBy = createdBy,
            ModifiedOn = now,
        };

    internal void Change(decimal weight, string modifiedBy, DateTime now)
    {
        if (weight == Weight)
        {
            return;
        }

        Weight = weight;
        ModifiedBy = modifiedBy;
        ModifiedOn = now;
    }
}
