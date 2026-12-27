namespace KRAFT.Results.Contracts.Platforms;

// The "Holl" part of /meets/{slug}/prepare. Groups are in group order; Unplaced lists lifters without a group ("Án holls").
public sealed record class MeetPreparation(
    string MeetSlug,
    string MeetTitle,
    bool IsRegistrationOpen,
    DateOnly? RegistrationClosesOn,
    int MaxGroupSize,
    bool HasDrawnLots,
    bool CanDrawLots,
    IReadOnlyList<PreparationPlatform> Platforms,
    IReadOnlyList<PreparationGroup> Groups,
    IReadOnlyList<PreparationLifter> Unplaced);
