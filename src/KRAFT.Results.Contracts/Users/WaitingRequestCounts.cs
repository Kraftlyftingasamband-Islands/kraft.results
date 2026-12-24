namespace KRAFT.Results.Contracts.Users;

// Club is what waits on the club the caller administers, Kraft what waits on KRAFT; each is null for a caller who cannot answer it.
public sealed record class WaitingRequestCounts(WaitingRequestCount? Club, WaitingRequestCount? Kraft);
