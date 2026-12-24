using System.Globalization;

namespace KRAFT.Results.Contracts.Athletes;

// The date of birth in a kennitala's ten digits: DDMMYY and the century digit (8, 9 or 0) at the end. The API stores
// it and the registration page shows it before saving, so both read it here.
public static class KennitalaDateOfBirth
{
    public static DateOnly? Read(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);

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
