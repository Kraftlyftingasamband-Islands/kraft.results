using KRAFT.Results.Contracts.Countries;

namespace KRAFT.Results.Contracts.Meets;

// A lifter on a meet's public list "Skráðir keppendur": a registration or a participation, never a kennitala or
// who registered whom. YearOfBirth is 0 and Club empty when unknown; BestResult is null when the lifter has none.
public sealed record class MeetRegisteredLifter(
    string Athlete,
    string AthleteSlug,
    string Gender,
    int YearOfBirth,
    string AgeCategory,
    string AgeCategorySlug,
    string WeightCategory,
    decimal WeightCategoryMaxWeight,
    string Club,
    ParticipationCountry Country,
    MeetRegisteredLifterBestResult? BestResult);
