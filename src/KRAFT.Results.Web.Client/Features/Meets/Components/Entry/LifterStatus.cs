using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// What a lifter's saved results say about them, by DOMAIN.md § Results entry.
internal static class LifterStatus
{
    // Old data holds zero, negative and near-maximum numbers where a lifter has no place.
    internal static int? StoredPlace(MeetParticipation lifter) =>
        lifter.Rank is > 0 and < int.MaxValue - 1 ? lifter.Rank : null;

    // A ban on the meet date, or three saved failed rounds in one discipline. Disqualified alone also covers a lifter
    // who has not lifted yet, so it does not count.
    internal static bool IsOut(MeetParticipation lifter, IReadOnlyList<Discipline> disciplines) =>
        lifter.BannedOnMeetDate
        || disciplines.Any(d => Enumerable.Range(1, 3).All(r =>
            lifter.Attempts.Any(a => a.Discipline == d && a.Round == r && a is { Weight: > 0, IsGood: false })));

    internal static bool IsComplete(MeetParticipation lifter, IReadOnlyList<Discipline> disciplines, bool hasTypedPlaces) =>
        HasEveryAttempt(lifter, disciplines)
        && (!hasTypedPlaces || StoredPlace(lifter) is not null || IsOut(lifter, disciplines));

    private static bool HasEveryAttempt(MeetParticipation lifter, IReadOnlyList<Discipline> disciplines) =>
        disciplines.All(d => Enumerable.Range(1, 3).All(r =>
            lifter.Attempts.Any(a => a.Discipline == d && a.Round == r && a.Weight > 0)));
}
