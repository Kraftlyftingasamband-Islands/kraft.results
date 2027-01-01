using KRAFT.Results.Contracts.Countries;

namespace KRAFT.Results.Contracts.Meets;

public sealed record class MeetParticipation(
    int ParticipationId,
    int MeetId,
    int Rank,
    string Athlete,
    string AthleteSlug,
    string Gender,
    int YearOfBirth,
    string AgeCategory,
    string AgeCategorySlug,
    string WeightCategory,
    string Club,
    string ClubSlug,
    string? ClubLogoImageFilename,
    ParticipationCountry Country,
    decimal? BodyWeight,
    decimal Total,
    decimal IpfPoints,
    bool Disqualified,
    IEnumerable<MeetAttempt> Attempts)
{
    // The upper limit of WeightCategory, which orders the classes.
    public required decimal WeightCategoryMaxWeight { get; init; }

    public IReadOnlyList<string> TotalRecordAgeCategories { get; init; } = [];

    public bool IsTotalRecord => TotalRecordAgeCategories.Count != 0;

    // 1-based within gender, by DOMAIN.md § Best lifter ordering; null when the participation is not ranked.
    public int? PointsRank { get; init; }

    // At meets with open and age classes, the 1-based place within gender, age class and weight class; Rank is then
    // the open-class place. Null at other meets and for lifters without a place.
    public int? AgeCategoryPlace { get; init; }

    // True when any attempt, a 4th attempt included, set a record at this meet (lift, single-lift or total).
    public bool HasRecord { get; init; }

    public int? ClubId { get; init; }

    // True when the athlete has a ban covering the meet date. Disqualified is also true for a lifter without a good
    // lift in a discipline, so it cannot tell the two apart. A ban is not public (DOMAIN.md § Who may see a ban), so
    // the list of a meet's participations fills this for admins only.
    public bool BannedOnMeetDate { get; init; }

    // The age categories the lifter may be moved to at this meet, by DOMAIN.md § Correcting a participation.
    public IReadOnlyList<string> EligibleAgeCategorySlugs { get; init; } = [];

    // The weight class of the registration weighed in with this participation, which a corrected body weight or age
    // category must keep (DOMAIN.md § Correcting a participation); null without a registration.
    public string? RegisteredWeightCategory { get; init; }
}
