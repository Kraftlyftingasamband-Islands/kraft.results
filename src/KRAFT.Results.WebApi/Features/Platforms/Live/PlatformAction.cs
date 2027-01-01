using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// One action of the table on a running platform (DOMAIN.md § Undo). OldValue holds what undo restores and NewValue what
// the action set, each as JSON of the kind's own record (PlatformActionValues). RulesBroken lists the codes of the IPF
// rules the table confirmed the action against; null when none was broken.
internal sealed class PlatformAction
{
    // For EF Core
    private PlatformAction()
    {
    }

    public int PlatformActionId { get; private set; }

    public int PlatformId { get; private set; }

    public PlatformActionKind Kind { get; private set; }

    public int? ParticipationId { get; private set; }

    // The session the lifter was in when the action was made; a later move leaves it. It may name a session since
    // deleted, and is null on older actions whose session is not known.
    public int? LiftingSessionId { get; private set; }

    public Discipline? Discipline { get; private set; }

    public short? Round { get; private set; }

    public string? OldValue { get; private set; }

    public string? NewValue { get; private set; }

    public string? RulesBroken { get; private set; }

    public string CreatedBy { get; private set; } = null!;

    public DateTime CreatedAt { get; private set; }

    public string? UndoneBy { get; private set; }

    public DateTime? UndoneAt { get; private set; }

    internal bool IsUndone => UndoneAt is not null;

    internal static PlatformAction Create(
        int platformId,
        PlatformActionKind kind,
        LiftSlot? slot,
        int? participationId,
        int liftingSessionId,
        object? oldValue,
        object? newValue,
        IReadOnlyCollection<BrokenRule> rulesBroken,
        string createdBy,
        DateTime now) =>
        new()
        {
            PlatformId = platformId,
            Kind = kind,
            ParticipationId = slot?.ParticipationId ?? participationId,
            LiftingSessionId = liftingSessionId,
            Discipline = slot?.Discipline,
            Round = slot?.Round,
            OldValue = oldValue is null ? null : JsonSerializer.Serialize(oldValue, oldValue.GetType(), JsonSerializerOptions.Web),
            NewValue = newValue is null ? null : JsonSerializer.Serialize(newValue, newValue.GetType(), JsonSerializerOptions.Web),
            RulesBroken = rulesBroken.Count == 0 ? null : string.Join(',', rulesBroken.Select(r => r.Code)),
            CreatedBy = createdBy,
            CreatedAt = now,
        };

    internal bool BrokeAny(IReadOnlySet<string> codes) =>
        RulesBroken is not null && RulesBroken.Split(',').Any(codes.Contains);

    internal T Old<T>() => JsonSerializer.Deserialize<T>(OldValue!, JsonSerializerOptions.Web)!;

    internal T New<T>() => JsonSerializer.Deserialize<T>(NewValue!, JsonSerializerOptions.Web)!;

    internal void Undo(string undoneBy, DateTime now)
    {
        UndoneBy = undoneBy;
        UndoneAt = now;
    }
}
