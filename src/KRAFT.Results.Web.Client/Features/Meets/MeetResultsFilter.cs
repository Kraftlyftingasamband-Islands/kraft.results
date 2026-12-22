using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

// A filter holds only values the meet offers; anything else from the address is unset.
public sealed record MeetResultsFilter
{
    internal const string RecordsOn = "true";

    private readonly bool _matchesEveryAgeCategory;

    private MeetResultsFilter(
        MeetResultsFilterChoice? gender,
        MeetResultsFilterChoice? ageCategory,
        bool recordsOnly,
        bool isOpenAndAgeClasses)
    {
        Gender = gender;
        AgeCategory = ageCategory;
        RecordsOnly = recordsOnly;
        _matchesEveryAgeCategory = isOpenAndAgeClasses
            && ageCategory?.Value == MeetParticipationGroups.OpenAgeCategorySlug;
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
            records == RecordsOn && options.RecordCount > 0,
            options.IsOpenAndAgeClasses);

    internal bool Matches(MeetParticipation participation) =>
        (Gender is not { } gender || participation.Gender == gender.Label)
        && (AgeCategory is not { } ageCategory
            || _matchesEveryAgeCategory
            || participation.AgeCategorySlug == ageCategory.Value)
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
