namespace KRAFT.Results.Web.Client.Features.Records.History;

/// <summary>
/// How long a record has stood, in Icelandic: days under one full month, otherwise years and months.
/// </summary>
public static class StandingDuration
{
    public static string Describe(DateOnly since, DateOnly today)
    {
        int months = ((today.Year - since.Year) * 12) + today.Month - since.Month;

        // A month is complete once today's day of month reaches the record date's day of month.
        if (today.Day < since.Day)
        {
            months--;
        }

        if (months < 1)
        {
            return Count(today.DayNumber - since.DayNumber, "dag", "daga");
        }

        int years = months / 12;
        int remainingMonths = months % 12;

        List<string> parts = [];

        if (years > 0)
        {
            parts.Add(Count(years, "ár", "ár"));
        }

        if (remainingMonths > 0)
        {
            parts.Add(Count(remainingMonths, "mánuð", "mánuði"));
        }

        return string.Join(" og ", parts);
    }

    // Icelandic takes the singular for a count ending in 1, except one ending in 11.
    private static string Count(int count, string singular, string plural) =>
        $"{count} {(count % 10 == 1 && count % 100 != 11 ? singular : plural)}";
}
