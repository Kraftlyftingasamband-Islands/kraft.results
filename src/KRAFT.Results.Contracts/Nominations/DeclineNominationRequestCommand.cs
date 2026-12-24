namespace KRAFT.Results.Contracts.Nominations;

// Reason is optional; the lifter sees it.
public sealed record class DeclineNominationRequestCommand(string? Reason);
