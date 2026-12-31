namespace KRAFT.Results.Contracts.Platforms;

// A lifter due in the current round without a weight to lift. Round is that round, which a typed weight is saved to.
public sealed record class MissingOpener(int ParticipationId, string Name, short Round);
