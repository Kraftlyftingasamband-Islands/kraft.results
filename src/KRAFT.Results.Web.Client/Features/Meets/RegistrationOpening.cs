using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

internal static class RegistrationOpening
{
    internal const string FieldId = "registration-opens-on";

    internal const string EmptyMeansNoRegistrations = "Autt þýðir að ekki er tekið við skráningum.";

    private static readonly string[] ChampionshipTitlePrefixes = ["Íslandsmeistaramót", "Bikarmeistaramót", "Bikarmót"];

    internal static string Hint(DateOnly? startDate)
    {
        if (startDate is not DateOnly date)
        {
            return EmptyMeansNoRegistrations;
        }

        RegistrationDeadlines deadlines = RegistrationDeadlines.For(date);

        return $"Félög geta skráð keppendur frá þessum degi til {DisplayFormat.Date(deadlines.RegistrationCloses)} og breytt þyngdarflokkum til {DisplayFormat.Date(deadlines.WeightClassChangesClose)}. {EmptyMeansNoRegistrations}";
    }

    internal static string AfterDeadlineMessage(DateOnly startDate) =>
        $"Skráning þarf að opna í síðasta lagi {DisplayFormat.Date(RegistrationDeadlines.For(startDate).RegistrationCloses)}, {RegistrationDeadlines.RegistrationClosesDaysBefore} degi fyrir mót.";

    internal static bool OpensAfterDeadline(DateOnly startDate, DateOnly opensOn) =>
        opensOn > RegistrationDeadlines.For(startDate).RegistrationCloses;

    // KRAFT opens registration about a month ahead, which is always before the 21-day deadline.
    internal static DateOnly Suggested(DateOnly startDate) => startDate.AddMonths(-1);

    internal static bool IsChampionshipTitle(string title)
    {
        string trimmed = title.TrimStart();
        return ChampionshipTitlePrefixes.Any(prefix => trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
