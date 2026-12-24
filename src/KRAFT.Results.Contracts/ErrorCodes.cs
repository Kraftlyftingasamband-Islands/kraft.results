namespace KRAFT.Results.Contracts;

public static class ErrorCodes
{
    public const string TeamsShortTitleExists = "Teams.ShortTitleExists";
    public const string TeamsTitleExists = "Teams.TitleExists";
    public const string TeamsHasParticipations = "Teams.HasParticipations";

    public const string AthletesAlreadyExists = "Athletes.AlreadyExists";

    public const string ClubHistoryOneSwitchPerYear = "ClubHistory.OneSwitchPerYear";
    public const string ClubHistoryDuplicateStartDate = "ClubHistory.DuplicateStartDate";
    public const string ClubHistorySameClubInARow = "ClubHistory.SameClubInARow";
    public const string ClubHistoryOnlyEntry = "ClubHistory.OnlyEntry";
    public const string ClubHistoryResultWouldLoseClub = "ClubHistory.ResultWouldLoseClub";

    public const string ClubAdminsClubNotIcelandic = "ClubAdmins.ClubNotIcelandic";
    public const string ClubAdminsLastClubAdmin = "ClubAdmins.LastClubAdmin";

    public const string MeetsAttemptOutOfOrder = "Meets.AttemptOutOfOrder";
    public const string MeetsRegistrationOnInternationalMeet = "Meets.RegistrationOnInternationalMeet";
    public const string MeetsRegistrationOpensAfterDeadline = "Meets.RegistrationOpensAfterDeadline";
}
