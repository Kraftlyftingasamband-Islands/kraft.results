using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Index;

// The filters chosen over the active athletes. A weight category always comes with its gender.
public sealed record class ActiveAthleteFilter(
    string? Gender,
    ActiveAthleteWeightCategory? WeightCategory,
    AthleteClub? Club)
{
    public static readonly ActiveAthleteFilter None = new(null, null, null);

    public bool IsEmpty => Gender is null && Club is null;

    public string Heading
    {
        get
        {
            if (Gender is null)
            {
                return "Virkir keppendur";
            }

            string genderLabel = Gender.ToGenderGroupLabel();
            return WeightCategory is null ? genderLabel : $"{genderLabel} í {WeightCategory.Title} kg flokki";
        }
    }

    public bool Matches(ActiveAthlete athlete)
    {
        ArgumentNullException.ThrowIfNull(athlete);

        return MatchesClub(athlete)
            && (Gender is null || athlete.Gender == Gender)
            && (WeightCategory is null || athlete.RecentWeightCategories.Any(w => w.Slug == WeightCategory.Slug));
    }

    public bool MatchesClub(ActiveAthlete athlete)
    {
        ArgumentNullException.ThrowIfNull(athlete);

        return Club is null || athlete.ClubSlug == Club.Slug;
    }

    public ActiveAthleteFilter WithGender(string gender) =>
        Gender == gender && WeightCategory is null
            ? this with { Gender = null }
            : this with { Gender = gender, WeightCategory = null };

    public ActiveAthleteFilter WithWeightCategory(string gender, ActiveAthleteWeightCategory weightCategory)
    {
        ArgumentNullException.ThrowIfNull(weightCategory);

        return WeightCategory?.Slug == weightCategory.Slug
            ? this with { Gender = null, WeightCategory = null }
            : this with { Gender = gender, WeightCategory = weightCategory };
    }

    public ActiveAthleteFilter WithClub(AthleteClub? club) => this with { Club = club };

    public IReadOnlyDictionary<string, object?> ToQuery() => new Dictionary<string, object?>
    {
        ["gender"] = Gender,
        ["class"] = WeightCategory?.Slug,
        ["club"] = Club?.Slug,
    };
}
