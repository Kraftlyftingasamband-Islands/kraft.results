using System.Globalization;

namespace KRAFT.Results.Web.Client;

public static class DisplayFormat
{
    private static readonly CultureInfo IcelandicCulture = new("is-IS");

    public static string Weight(decimal value) =>
        value.ToString("0.0", IcelandicCulture);

    // An attempt field shows every digit the database stores (two decimals), so editing never rounds a saved weight.
    public static string AttemptWeight(decimal value) =>
        value.ToString("0.0#", IcelandicCulture);

    // A clock counting down, such as a lifter's minute: m:ss, never below 0:00.
    public static string Countdown(TimeSpan remaining)
    {
        int seconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
        return string.Create(IcelandicCulture, $"{seconds / 60}:{seconds % 60:D2}");
    }

    public static string BodyWeight(decimal value) =>
        value.ToString("0.00", IcelandicCulture);

    public static string Points(decimal value) =>
        value.ToString("0.00", IcelandicCulture);

    public static string AxisTick(decimal value) =>
        value.ToString("0.##", IcelandicCulture);

    // A disc's weight as written on it: no trailing zeros (25, 2,5, 1,25).
    public static string DiscWeight(decimal value) =>
        value.ToString("0.##", IcelandicCulture);

    public static string SvgNumber(double value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Date(DateOnly value) =>
        value.ToString("dd.MM.yyyy", IcelandicCulture);

    public static string Date(DateTime value) =>
        value.ToString("dd.MM.yyyy", IcelandicCulture);

    public static string Time(DateTime value) =>
        value.ToString("HH:mm", IcelandicCulture);

    // A length of time in whole minutes: "5 klst. og 50 mín.", "5 klst." or "50 mín.".
    public static string HoursAndMinutes(TimeSpan length)
    {
        int hours = (int)length.TotalHours;

        return (hours, length.Minutes) switch
        {
            (0, int minutes) => $"{minutes} mín.",
            (_, 0) => $"{hours} klst.",
            (_, int minutes) => $"{hours} klst. og {minutes} mín.",
        };
    }

    public static string MonthYear(DateOnly value) =>
        value.ToString("MMM yyyy", IcelandicCulture);

    public static (string Day, string Month) DayMonth(DateOnly value) =>
        (value.Day.ToString(IcelandicCulture), value.ToString("MMM", IcelandicCulture));

    public static string IsoDate(DateOnly value) =>
        value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Icelandic singular for numbers ending in 1, except those ending in 11.
    public static bool IsSingular(int count) =>
        count % 10 == 1 && count % 100 != 11;

    public static string AthleteCount(int count) =>
        IsSingular(count) ? $"{count} keppandi" : $"{count} keppendur";

    // Whole counts group thousands with a dot, as Icelandic does (2.114).
    public static string Count(int count) =>
        count.ToString("N0", IcelandicCulture);

    public static string ActiveAthleteCount(int count) =>
        IsSingular(count) ? $"{count} virkur" : $"{count} virkir";

    public static string RegistrationCount(int count) =>
        IsSingular(count) ? $"{count} skráður" : $"{count} skráðir";

    public static string DayOfMonth(DateOnly value) =>
        value.ToString("d'.'", IcelandicCulture);

    public static string WeekdayShort(DateOnly value) =>
        value.ToString("ddd", IcelandicCulture);

    public static string WeekdayAndDate(DateOnly value) =>
        $"{WeekdayShort(value)} {Date(value)}";

    public static string DayMonthShort(DateOnly value) =>
        value.ToString("d. MMM", IcelandicCulture);

    public static string DayMonthLong(DateOnly value) =>
        value.ToString("d. MMMM", IcelandicCulture);

    public static string MonthName(DateOnly value)
    {
        string name = value.ToString("MMMM", IcelandicCulture);

        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        return IcelandicCulture.TextInfo.ToUpper(name[0]) + name[1..];
    }

    public static string MonthNameYear(DateOnly value) =>
        $"{MonthName(value)} {value.ToString("yyyy", IcelandicCulture)}";

    /// <summary>
    /// Attempts to parse a weight value from user input.
    /// Accepts both comma (<c>,</c>) and dot (<c>.</c>) as the decimal separator.
    /// Accepts a leading sign (negative values represent failed lift attempts).
    /// Rejects input containing more than one separator, null, whitespace, or non-numeric text.
    /// Returns <see langword="false"/> and sets <paramref name="value"/> to zero on failure.
    /// </summary>
    public static bool TryParseWeight(string? input, out decimal value)
    {
        value = 0m;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();

        int commaCount = 0;
        int dotCount = 0;

        foreach (char c in trimmed)
        {
            if (c == ',')
            {
                commaCount++;
            }
            else if (c == '.')
            {
                dotCount++;
            }
        }

        // Reject ambiguous strings with multiple separators (e.g. "1.500,5" — thousands + decimal)
        if (commaCount + dotCount > 1)
        {
            return false;
        }

        // Normalize a lone dot to comma so is-IS parses it as decimal
        string normalized = dotCount == 1 && commaCount == 0
            ? trimmed.Replace('.', ',')
            : trimmed;

        return decimal.TryParse(
            normalized,
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            IcelandicCulture,
            out value);
    }
}
