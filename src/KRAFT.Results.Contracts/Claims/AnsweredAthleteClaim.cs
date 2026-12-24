namespace KRAFT.Results.Contracts.Claims;

public sealed record class AnsweredAthleteClaim(
    int ClaimId,
    string UserName,
    string? UserEmail,
    string AthleteSlug,
    string AthleteName,
    AnsweredAthleteClaimOutcome Outcome,
    DateTime AnsweredOn,
    string AnsweredBy);
