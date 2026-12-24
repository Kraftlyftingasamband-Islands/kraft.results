using System.Globalization;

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

    // The date of birth in a kennitala: DDMMYY and a century digit, as the API reads it.
    internal static DateOnly? DateOfBirthIn(string? kennitala)
    {
        string digits = (kennitala ?? string.Empty).Trim().Replace("-", string.Empty, StringComparison.Ordinal);

        if (digits.Length != 10 || !digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        int? century = digits[9] switch
        {
            '8' => 1800,
            '9' => 1900,
            '0' => 2000,
            _ => null,
        };

        if (century is null)
        {
            return null;
        }

        int day = int.Parse(digits[..2], CultureInfo.InvariantCulture);
        int month = int.Parse(digits[2..4], CultureInfo.InvariantCulture);
        int year = century.Value + int.Parse(digits[4..6], CultureInfo.InvariantCulture);

        return month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new DateOnly(year, month, day)
            : null;
    }
}
