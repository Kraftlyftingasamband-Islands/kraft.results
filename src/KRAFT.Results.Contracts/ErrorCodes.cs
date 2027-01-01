namespace KRAFT.Results.Contracts;

public static class ErrorCodes
{
    public const string TeamsShortTitleExists = "Teams.ShortTitleExists";
    public const string TeamsTitleExists = "Teams.TitleExists";
    public const string TeamsHasParticipations = "Teams.HasParticipations";

    public const string AthletesAlreadyExists = "Athletes.AlreadyExists";
    public const string AthletesHasActiveClaim = "Athletes.HasActiveClaim";
    public const string AthletesKennitalaInClub = "Athletes.KennitalaInClub";
    public const string AthletesKennitalaInOtherClub = "Athletes.KennitalaInOtherClub";

    public const string BansFromDateAfterToDate = "Bans.FromDateAfterToDate";
    public const string BansDateOutOfRange = "Bans.DateOutOfRange";
    public const string BansDuplicate = "Bans.Duplicate";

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
    public const string ClubHistoryStartDateInFuture = "ClubHistory.StartDateInFuture";
    public const string ClubHistoryStartDateRequired = "ClubHistory.StartDateRequired";

    public const string ClubAdminsClubNotIcelandic = "ClubAdmins.ClubNotIcelandic";
    public const string ClubAdminsLastClubAdmin = "ClubAdmins.LastClubAdmin";
    public const string ClubAdminsAthleteNotInClub = "ClubAdmins.AthleteNotInClub";
    public const string ClubAdminsForbidden = "ClubAdmins.Forbidden";

    public const string RecordsStandardHasLifter = "Records.StandardHasLifter";
    public const string RecordsInvalidStandardWeight = "Records.InvalidStandardWeight";
    public const string RecordsInvalidStandardSlot = "Records.InvalidStandardSlot";

    public const string MeetOperatorsForbidden = "MeetOperators.Forbidden";
    public const string MeetOperatorsMeetEnded = "MeetOperators.MeetEnded";

    public const string PreparationInternationalMeet = "Preparation.InternationalMeet";
    public const string PreparationRegistrationOpen = "Preparation.RegistrationOpen";
    public const string PreparationLotsLocked = "Preparation.LotsLocked";
    public const string PreparationLotNumberTaken = "Preparation.LotNumberTaken";
    public const string PreparationLotNumberMustBePositive = "Preparation.LotNumberMustBePositive";
    public const string PreparationLifterNotFound = "Preparation.LifterNotFound";
    public const string PreparationGroupNotFound = "Preparation.GroupNotFound";
    public const string PreparationPlatformNotFound = "Preparation.PlatformNotFound";
    public const string PreparationGroupNotEmpty = "Preparation.GroupNotEmpty";
    public const string PreparationPlatformNotEmpty = "Preparation.PlatformNotEmpty";
    public const string PreparationChanged = "Preparation.Changed";
    public const string PreparationSessionWithoutWeighIn = "Preparation.SessionWithoutWeighIn";
    public const string PreparationSessionFull = "Preparation.SessionFull";
    public const string PreparationSessionNotFound = "Preparation.SessionNotFound";
    public const string PreparationDayOutsideMeet = "Preparation.DayOutsideMeet";
    public const string PreparationSessionsOutOfOrder = "Preparation.SessionsOutOfOrder";
    public const string WeighInLiftNotContested = "WeighIn.LiftNotContested";
    public const string WeighInOpenerMustBePositive = "WeighIn.OpenerMustBePositive";
    public const string WeighInRackSettingOutOfRange = "WeighIn.RackSettingOutOfRange";
    public const string WeighInRackPositionUnknown = "WeighIn.RackPositionUnknown";
    public const string WeighInRackSettingUnknown = "WeighIn.RackSettingUnknown";
    public const string WeighInNoteTooLong = "WeighIn.NoteTooLong";
    public const string WeighInDuplicateOpener = "WeighIn.DuplicateOpener";
    public const string WeighInOpenersLocked = "WeighIn.OpenersLocked";
    public const string WeighInChanged = "WeighIn.Changed";
    public const string WeighInOpenersQuestionable = "WeighIn.OpenersQuestionable";
    public const string ScheduleNotPublished = "Schedule.NotPublished";
    public const string PlatformsMeetNotOngoing = "Platforms.MeetNotOngoing";
    public const string PlatformsNotCurrent = "Platforms.NotCurrent";
    public const string PlatformsBarNotReady = "Platforms.BarNotReady";
    public const string PlatformsRoundAlreadyMarked = "Platforms.RoundAlreadyMarked";
    public const string PlatformsChanged = "Platforms.Changed";
    public const string PlatformsWeightMustBePositive = "Platforms.WeightMustBePositive";
    public const string PlatformsLiftNotContested = "Platforms.LiftNotContested";
    public const string PlatformsRoundUnknown = "Platforms.RoundUnknown";
    public const string PlatformsWeightBreaksRule = "Platforms.WeightBreaksRule";
    public const string PlatformsNothingToUndo = "Platforms.NothingToUndo";
    public const string PlatformsUndoNotNewest = "Platforms.UndoNotNewest";
    public const string PlatformsAttemptNotMarked = "Platforms.AttemptNotMarked";
    public const string PlatformsExtraAttemptNotAllowed = "Platforms.ExtraAttemptNotAllowed";
    public const string PlatformsSkipNotAllowed = "Platforms.SkipNotAllowed";
    public const string PlatformsAlreadyWithdrawn = "Platforms.AlreadyWithdrawn";
    public const string PlatformsNotWithdrawn = "Platforms.NotWithdrawn";
    public const string DisplaysNotFound = "Displays.NotFound";

    public const string MeetsAttemptOutOfOrder = "Meets.AttemptOutOfOrder";
    public const string MeetsAttemptChanged = "Meets.AttemptChanged";
    public const string MeetsRegistrationOnInternationalMeet = "Meets.RegistrationOnInternationalMeet";
    public const string MeetsRegistrationOpensAfterDeadline = "Meets.RegistrationOpensAfterDeadline";
    public const string MeetsOutsideRegisteredWeightClass = "Meets.OutsideRegisteredWeightClass";
    public const string MeetsAgeGroupsRequired = "Meets.AgeGroupsRequired";
    public const string MeetsAgeGroupNotOffered = "Meets.AgeGroupNotOffered";
    public const string MeetsDateOfBirthMissing = "Meets.DateOfBirthMissing";
    public const string MeetsAgeCategoryNotEligible = "Meets.AgeCategoryNotEligible";
    public const string MeetsAlreadyExists = "Meets.AlreadyExists";
    public const string MeetsAgeGroupInUse = "Meets.AgeGroupInUse";
    public const string MeetsEndDateBeforeStartDate = "Meets.EndDateBeforeStartDate";
    public const string MeetsLiftersChanged = "Meets.LiftersChanged";

    public const string MeetsHasNominations = "Meets.HasNominations";
    public const string AthletesHasNominations = "Athletes.HasNominations";

    public const string NominationsNotFound = "Nominations.NotFound";
    public const string NominationsAthleteNotInClub = "Nominations.AthleteNotInClub";
    public const string NominationsMembershipTooShort = "Nominations.MembershipTooShort";
    public const string NominationsAthleteBanned = "Nominations.AthleteBanned";
    public const string NominationsTooYoung = "Nominations.TooYoung";
    public const string NominationsDateOfBirthMissing = "Nominations.DateOfBirthMissing";
    public const string NominationsAgeGroupNotOffered = "Nominations.AgeGroupNotOffered";
    public const string NominationsAlreadyRegistered = "Nominations.AlreadyRegistered";
    public const string NominationsKennitalaMissing = "Nominations.KennitalaMissing";
    public const string NominationsRegistrationNotOpen = "Nominations.RegistrationNotOpen";
    public const string NominationsRegistrationClosed = "Nominations.RegistrationClosed";
    public const string NominationsMeetTakesNoRegistrations = "Nominations.MeetTakesNoRegistrations";
    public const string NominationsAgeCategoryNotOffered = "Nominations.AgeCategoryNotOffered";
    public const string NominationsWeightCategoryNotOffered = "Nominations.WeightCategoryNotOffered";
    public const string NominationsMeetStarted = "Nominations.MeetStarted";
    public const string NominationsWeightClassChangesClosed = "Nominations.WeightClassChangesClosed";
    public const string NominationsHasParticipation = "Nominations.HasParticipation";
    public const string NominationsRemovalReasonRequired = "Nominations.RemovalReasonRequired";
    public const string NominationsNoLinkedAthlete = "Nominations.NoLinkedAthlete";
    public const string NominationsNoClub = "Nominations.NoClub";
    public const string NominationsRequestNotWaiting = "Nominations.RequestNotWaiting";
    public const string NominationsDeclineReasonTooLong = "Nominations.DeclineReasonTooLong";
    public const string NominationsRequestChanged = "Nominations.RequestChanged";

    // One code for an unknown, replaced, used or expired link, so the answer tells nothing about which.
    public const string UsersPasswordResetLinkDead = "Users.PasswordResetLinkDead";
}
