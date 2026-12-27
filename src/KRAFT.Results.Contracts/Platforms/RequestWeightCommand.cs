namespace KRAFT.Results.Contracts.Platforms;

public sealed record class RequestWeightCommand(int ParticipationId, Discipline Discipline, short Round, decimal Weight);
