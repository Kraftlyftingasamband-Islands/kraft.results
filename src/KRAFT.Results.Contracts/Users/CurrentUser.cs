namespace KRAFT.Results.Contracts.Users;

public sealed record class CurrentUser(CurrentUserAthlete? Athlete, CurrentUserClub? AdministeredClub, CurrentUserClaim? WaitingClaim);
