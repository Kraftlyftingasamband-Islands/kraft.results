using KRAFT.Results.Contracts.Clubs;

namespace KRAFT.Results.Contracts.Users;

public sealed record class UserEditDetails(
    string FirstName,
    string LastName,
    string? Email,
    IReadOnlyList<string> Roles,
    int? ClubAdminClubId,
    IReadOnlyList<ClubOption> IcelandicClubs,
    string? LinkedAthleteName,
    int? LinkedAthleteClubId,
    DateOnly? LinkedAthleteNextSwitch);
