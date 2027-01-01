namespace KRAFT.Results.Contracts.Platforms;

// The action "Afturkalla" would take back (DOMAIN.md § Undo). Weight and Good are the values the action set, not what the
// round holds now; each is null for a kind that sets none, and Round for a kind that is not about one round.
public sealed record class PlatformUndoAction(
    int PlatformActionId,
    PlatformActionKind Kind,
    string Name,
    short? Round,
    decimal? Weight,
    bool? Good);
