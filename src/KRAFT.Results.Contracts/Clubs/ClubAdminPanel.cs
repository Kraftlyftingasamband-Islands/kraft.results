using KRAFT.Results.Contracts.Claims;

namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubAdminPanel(
    int ClubId,
    string Slug,
    string Title,
    IReadOnlyList<WaitingAthleteClaim> WaitingClaims,
    IReadOnlyList<ClubAdminMember> Admins,
    IReadOnlyList<ClubLinkedUser> LinkedUsers);
