namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubLinkedUser(
    int UserId,
    int ClaimId,
    string Name,
    string? Email,
    string AthleteSlug,
    string AthleteName,
    int? AthleteBirthYear);
