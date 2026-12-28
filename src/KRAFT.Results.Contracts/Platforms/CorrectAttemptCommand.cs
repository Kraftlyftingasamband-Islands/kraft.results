namespace KRAFT.Results.Contracts.Platforms;

// Changes the weight or result of a marked attempt. Confirmed saves a weight that breaks an IPF rule.
public sealed record class CorrectAttemptCommand(int ParticipationId, Discipline Discipline, short Round, decimal Weight, bool Good, bool Confirmed = false);
