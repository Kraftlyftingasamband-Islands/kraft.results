namespace KRAFT.Results.Contracts.Platforms;

// Names the lifter, lift and round a press is for, so a press meant for another lifter is refused.
public sealed record class LiftCommand(int ParticipationId, Discipline Discipline, short Round);
