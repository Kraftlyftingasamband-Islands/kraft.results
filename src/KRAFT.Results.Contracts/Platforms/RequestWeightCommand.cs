namespace KRAFT.Results.Contracts.Platforms;

// Confirmed saves a weight that breaks an IPF rule; without it such a weight answers 409 and nothing is saved.
public sealed record class RequestWeightCommand(int ParticipationId, Discipline Discipline, short Round, decimal Weight, bool Confirmed = false);
