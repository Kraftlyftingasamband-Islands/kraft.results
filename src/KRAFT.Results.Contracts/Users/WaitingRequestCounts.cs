namespace KRAFT.Results.Contracts.Users;

// Club is what waits on the club the caller administers, Kraft what waits on KRAFT; each is null for a caller who cannot answer it.
// Revision changes whenever the set of requests and claims the caller can answer changes, even when no number does,
// so open lists know to fetch again.
public sealed record class WaitingRequestCounts(WaitingRequestCount? Club, WaitingRequestCount? Kraft, string Revision);
