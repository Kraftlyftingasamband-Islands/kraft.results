namespace KRAFT.Results.Contracts;

public static class ErrorCodes
{
    public const string TeamsShortTitleExists = "Teams.ShortTitleExists";
    public const string TeamsTitleExists = "Teams.TitleExists";
    public const string TeamsHasParticipations = "Teams.HasParticipations";

    public const string AthletesAlreadyExists = "Athletes.AlreadyExists";
    public const string AthletesHasActiveClaim = "Athletes.HasActiveClaim";

    public const string AthleteClaimsNotFound = "AthleteClaims.NotFound";
    public const string AthleteClaimsNotWaiting = "AthleteClaims.NotWaiting";
    public const string AthleteClaimsNotApproved = "AthleteClaims.NotApproved";
    public const string AthleteClaimsAthleteLinked = "AthleteClaims.AthleteLinked";
    public const string AthleteClaimsUserHasClaim = "AthleteClaims.UserHasClaim";
    public const string AthleteClaimsNotOwner = "AthleteClaims.NotOwner";
    public const string AthleteClaimsClubAdminOfOtherClub = "AthleteClaims.ClubAdminOfOtherClub";
    public const string AthleteClaimsOwnClaim = "AthleteClaims.OwnClaim";

    public const string KennitalaInvalid = "Kennitala.Invalid";
    public const string KennitalaDateOfBirthMismatch = "Kennitala.DateOfBirthMismatch";
    public const string KennitalaTaken = "Kennitala.Taken";
    public const string KennitalaForbidden = "Kennitala.Forbidden";
    public const string KennitalaOnlyGlobalAdminChanges = "Kennitala.OnlyGlobalAdminChanges";

    public const string ClubHistoryOneSwitchPerYear = "ClubHistory.OneSwitchPerYear";
    public const string ClubHistoryDuplicateStartDate = "ClubHistory.DuplicateStartDate";
    public const string ClubHistorySameClubInARow = "ClubHistory.SameClubInARow";
    public const string ClubHistoryOnlyEntry = "ClubHistory.OnlyEntry";
    public const string ClubHistoryResultWouldLoseClub = "ClubHistory.ResultWouldLoseClub";
    public const string ClubHistoryAthleteIsClubAdmin = "ClubHistory.AthleteIsClubAdmin";

    public const string ClubAdminsClubNotIcelandic = "ClubAdmins.ClubNotIcelandic";
    public const string ClubAdminsLastClubAdmin = "ClubAdmins.LastClubAdmin";
    public const string ClubAdminsAthleteNotInClub = "ClubAdmins.AthleteNotInClub";
    public const string ClubAdminsForbidden = "ClubAdmins.Forbidden";

    public const string MeetsAttemptOutOfOrder = "Meets.AttemptOutOfOrder";
    public const string MeetsRegistrationOnInternationalMeet = "Meets.RegistrationOnInternationalMeet";
    public const string MeetsRegistrationOpensAfterDeadline = "Meets.RegistrationOpensAfterDeadline";
}
