using System.Globalization;

using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Index;

// One row of an athlete list. Recent weight classes are known only for active athletes from the
// overview; ActiveLabel marks an active athlete in lists of everyone, such as a letter page.
public sealed record class AthleteListItem(
    string? Slug,
    string Name,
    int? YearOfBirth,
    string? Club,
    IReadOnlyList<ActiveAthleteWeightCategory>? RecentWeightCategories,
    int ParticipationCount,
    string? ActiveLabel = null)
{
    private static readonly CultureInfo Icelandic = CultureInfo.GetCultureInfo("is-IS");

    public string Initial => Name.Length == 0 ? string.Empty : Name[..1].ToUpper(Icelandic);

    internal static AthleteListItem From(ActiveAthlete athlete) =>
        new(athlete.Slug, athlete.Name, athlete.YearOfBirth, athlete.Club, athlete.RecentWeightCategories, athlete.ParticipationCount);

    internal static AthleteListItem From(AthleteSummary athlete) =>
        new(athlete.Slug, athlete.Name, athlete.YearOfBirth, athlete.Club, null, athlete.ParticipationCount, ActiveLabelOf(athlete));

    private static string? ActiveLabelOf(AthleteSummary athlete) => athlete switch
    {
        { IsActive: false } => null,
        { Gender: "f" } => "Virk",
        _ => "Virkur",
    };
}
