namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubAdminMember(
    int UserId,
    string Name,
    DateTime AppointedOn,
    string AppointedBy,
    bool IsCaller);
