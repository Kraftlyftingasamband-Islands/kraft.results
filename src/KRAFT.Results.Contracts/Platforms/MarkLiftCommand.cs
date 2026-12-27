namespace KRAFT.Results.Contracts.Platforms;

public sealed record class MarkLiftCommand(int ParticipationId, Discipline Discipline, short Round, bool Good);
