using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

// A filter holds only values the meet offers; anything else from the address is unset.
public sealed record MeetResultsFilter
{
    internal const string RecordsOn = "true";

    private MeetResultsFilter(MeetResultsFilterChoice? gender, MeetResultsFilterChoice? ageCategory, bool recordsOnly)
    {
        Gender = gender;
        AgeCategory = ageCategory;
        RecordsOnly = recordsOnly;
    }

    internal MeetResultsFilterChoice? Gender { get; }

    internal MeetResultsFilterChoice? AgeCategory { get; }

    internal bool RecordsOnly { get; }

    internal static MeetResultsFilter From(
        MeetResultsFilterOptions options,
        string? gender,
        string? ageCategory,
        string? records) =>
        new(
            Find(options.Genders, gender),
            Find(options.AgeCategories, ageCategory),
            records == RecordsOn && options.RecordCount > 0);

    internal bool Matches(MeetParticipation participation) =>
        (Gender is not { } gender || participation.Gender == gender.Label)
        && (AgeCategory is not { } ageCategory || participation.AgeCategorySlug == ageCategory.Value)
        && (!RecordsOnly || participation.HasRecord);

    private static MeetResultsFilterChoice? Find(IReadOnlyList<MeetResultsFilterChoice> choices, string? value)
    {
        foreach (MeetResultsFilterChoice choice in choices)
        {
            if (choice.Value == value)
            {
                return choice;
            }
        }

        return null;
    }
}
