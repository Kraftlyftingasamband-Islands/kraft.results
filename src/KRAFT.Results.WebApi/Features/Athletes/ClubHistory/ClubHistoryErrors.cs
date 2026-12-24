using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal static class ClubHistoryErrors
{
    internal const string EntryNotFoundCode = "ClubHistory.EntryNotFound";

    internal static Error EntryNotFound => new(
        EntryNotFoundCode,
        "Club history entry not found.");

    internal static Error OneSwitchPerYear => new(
        ErrorCodes.ClubHistoryOneSwitchPerYear,
        "An athlete may switch clubs once per calendar year unless the board grants an exemption.");

    internal static Error DuplicateStartDate => new(
        ErrorCodes.ClubHistoryDuplicateStartDate,
        "Another club history entry starts on that date.");

    internal static Error SameClubInARow => new(
        ErrorCodes.ClubHistorySameClubInARow,
        "Two club history entries in a row cannot have the same club.");

    internal static Error OnlyEntry => new(
        ErrorCodes.ClubHistoryOnlyEntry,
        "The only club history entry cannot be removed.");

    // The description is shown as is on the registration page, so it is in Icelandic.
    internal static Error StartDateInFuture => new(
        ErrorCodes.ClubHistoryStartDateInFuture,
        "Dagsetningin má ekki vera í framtíðinni.");

    // The description is shown as is on the registration page, so it is in Icelandic.
    internal static Error StartDateRequired => new(
        ErrorCodes.ClubHistoryStartDateRequired,
        "Dagsetning í félaginu vantar.");

    internal static Error ResultWouldLoseClub => new(
        ErrorCodes.ClubHistoryResultWouldLoseClub,
        "The change would leave a result that has a club without one.");

    // The description is shown as is in the club history dialogs, so it is in Icelandic.
    internal static Error AthleteIsClubAdmin(string athleteName, string clubTitle) => new(
        ErrorCodes.ClubHistoryAthleteIsClubAdmin,
        $"{athleteName} er stjórnandi félagsins {clubTitle}. Taka þarf það hlutverk af áður en skipt er um félag.");

    internal static bool IsConflict(string code) =>
        code is ErrorCodes.ClubHistoryOneSwitchPerYear
            or ErrorCodes.ClubHistoryDuplicateStartDate
            or ErrorCodes.ClubHistorySameClubInARow
            or ErrorCodes.ClubHistoryOnlyEntry
            or ErrorCodes.ClubHistoryResultWouldLoseClub
            or ErrorCodes.ClubHistoryAthleteIsClubAdmin;
}
