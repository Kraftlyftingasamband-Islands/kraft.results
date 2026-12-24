using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

// The texts of the dialogs a club uses to add a lifter and correct a joining date (DOMAIN.md § Club history).
internal static class ClubLifterText
{
    internal const string KennitalaInClub = "Þessi keppandi er þegar í félaginu.";
    internal const string KennitalaInOtherClub = "Þessi keppandi er skráður í annað félag. Hafðu samband við KRAFT til að skrá félagaskipti.";
    internal const string AlreadyRegistered = "Þessi keppandi er þegar skráður. Hafðu samband við KRAFT.";
    internal const string KennitalaInvalid = "Kennitalan er ekki gild.";
    internal const string StartDateInFuture = "Dagsetningin má ekki vera í framtíðinni.";
    internal const string ResultWouldLoseClub = "Úrslit keppandans myndu missa félagið. Hafðu samband við KRAFT.";
    internal const string KennitalaPrivacy = "Aðeins KRAFT og stjórnendur félagsins sjá kennitöluna.";
    internal const string AddedDateNotice = "KRAFT sér að félagið skráði dagsetninguna.";
    internal const string Failed = "Villa kom upp. Reyndu aftur síðar.";

    internal static string DateOfBirth(DateOnly dateOfBirth) => $"Fæðingardagur: {DisplayFormat.Date(dateOfBirth)}.";

    internal static string CorrectedDateNotice(DateOnly previous) =>
        $"Var {DisplayFormat.Date(previous)}. KRAFT sér að félagið breytti dagsetningunni.";

    internal static DateOnly? DateOfBirthIn(string? kennitala)
        => KennitalaDateOfBirth.Read((kennitala ?? string.Empty).Trim().Replace("-", string.Empty, StringComparison.Ordinal));
}
