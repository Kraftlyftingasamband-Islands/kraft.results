using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Progression;

public sealed record ProgressionPoint(
    DateOnly Date,
    string Meet,
    string MeetHref,
    int? Place,
    decimal? BodyWeight,
    decimal Squat,
    decimal Bench,
    decimal Deadlift,
    decimal Total,
    decimal? Points)
{
    public bool IsFirstPlace => Place == 1;

    public string? PlaceText => Place is int place ? $"{place}. sæti" : null;

    public static IReadOnlyList<ProgressionPoint> Series(IEnumerable<AthleteParticipation> participations, bool isClassic) =>
        participations
            .Where(p => p.MeetType == Constants.Powerlifting && !p.IsDisqualified && p.IsClassic == isClassic)
            .OrderBy(p => p.Date)
            .Select(From)
            .ToList();

    private static ProgressionPoint From(AthleteParticipation participation)
    {
        bool hasPlace = participation.Rank > 0 && participation.Rank < int.MaxValue - 1;

        return new ProgressionPoint(
            Date: participation.Date,
            Meet: participation.Meet,
            MeetHref: SlugSanitizer.SlugHref("/meets/", participation.MeetSlug),
            Place: hasPlace ? participation.Rank : null,
            BodyWeight: participation.BodyWeight,
            Squat: participation.Squat,
            Bench: participation.Benchpress,
            Deadlift: participation.Deadlift,
            Total: participation.Total,
            Points: participation.IpfPoints);
    }
}
