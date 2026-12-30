namespace KRAFT.Results.Contracts.Platforms;

// WeighInFrom is the typed time only; null clears it, and the session follows the one before it again.
public sealed record class ChangeSessionCommand(DateOnly Day, TimeOnly? WeighInFrom);
