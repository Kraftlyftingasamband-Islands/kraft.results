using System.Globalization;

using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Index;

// The filter choices the active athletes offer: per gender, every recent weight category; and every club.
public sealed class ActiveAthleteFilterOptions
{
    private static readonly StringComparer TitleComparer = StringComparer.Create(CultureInfo.GetCultureInfo("is-IS"), ignoreCase: false);

    private static readonly string[] GenderOrder = ["f", "m"];

    private ActiveAthleteFilterOptions(
        IReadOnlyList<ActiveAthleteGenderClasses> genders,
        IReadOnlyList<AthleteClub> clubs)
    {
        Genders = genders;
        Clubs = clubs;
    }

    public IReadOnlyList<ActiveAthleteGenderClasses> Genders { get; }

    public IReadOnlyList<AthleteClub> Clubs { get; }

    public static ActiveAthleteFilterOptions From(IReadOnlyList<ActiveAthlete> athletes)
    {
        List<ActiveAthleteGenderClasses> genders = GenderOrder
            .Select(gender => new ActiveAthleteGenderClasses(
                gender,
                athletes
                    .Where(a => a.Gender == gender)
                    .SelectMany(a => a.RecentWeightCategories)
                    .DistinctBy(w => w.Slug, StringComparer.Ordinal)
                    .OrderBy(w => w.Order)
                    .ThenBy(w => w.Slug, StringComparer.Ordinal)
                    .ToList()))
            .ToList();

        List<AthleteClub> clubs = athletes
            .Where(a => a.ClubSlug is not null && a.Club is not null)
            .Select(a => new AthleteClub(a.ClubSlug!, a.Club!))
            .DistinctBy(c => c.Slug, StringComparer.Ordinal)
            .OrderBy(c => c.Title, TitleComparer)
            .ToList();

        return new ActiveAthleteFilterOptions(genders, clubs);
    }

    // Reads the filters from the address. A value the options do not offer is ignored; a weight
    // category of the other gender is ignored, and one without a gender brings its own.
    public ActiveAthleteFilter Resolve(string? gender, string? weightCategorySlug, string? clubSlug)
    {
        AthleteClub? club = Clubs.FirstOrDefault(c => c.Slug == clubSlug);
        ActiveAthleteGenderClasses? chosenGender = Genders.FirstOrDefault(g => g.Gender == gender);

        IEnumerable<ActiveAthleteGenderClasses> candidates = chosenGender is null ? Genders : [chosenGender];
        foreach (ActiveAthleteGenderClasses candidate in candidates)
        {
            ActiveAthleteWeightCategory? weightCategory = candidate.WeightCategories.FirstOrDefault(w => w.Slug == weightCategorySlug);
            if (weightCategory is not null)
            {
                return new ActiveAthleteFilter(candidate.Gender, weightCategory, club);
            }
        }

        return new ActiveAthleteFilter(chosenGender?.Gender, null, club);
    }
}
