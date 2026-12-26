namespace KRAFT.Results.Contracts.Claims;

public sealed record class WaitingAthleteClaim(
    int ClaimId,
    string UserName,
    string? UserEmail,
    string AthleteSlug,
    string AthleteName,
    int? AthleteBirthYear,
    string? AthleteClub,
    DateTime RequestedOn,
    int ClaimantCount,
    bool WaitsOnClub,
    bool UserIsSelfRegistered);
