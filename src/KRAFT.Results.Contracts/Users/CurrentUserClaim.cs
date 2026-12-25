namespace KRAFT.Results.Contracts.Users;

// The caller's own claim that still waits on an answer; WaitsOnClub is false when KRAFT answers it.
public sealed record class CurrentUserClaim(string AthleteSlug, string AthleteName, bool WaitsOnClub);
