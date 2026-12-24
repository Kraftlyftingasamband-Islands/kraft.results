namespace KRAFT.Results.Contracts.Users;

public sealed record class ChangeClubAdminCommand(int? ClubId, bool Confirmed);
