using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Clubs;

internal static class ClubResults
{
    // A club's results are the participations recorded for it at the time of the meet, with at least
    // one attempt, in a started meet with published results (DOMAIN.md § Club results and seasons).
    internal static IQueryable<Participation> WhereClubResults(this IQueryable<Participation> participations, DateTime today) =>
        participations.Where(p => p.ClubId != null
            && p.Attempts.Count > 0
            && p.Meet.PublishedResults
            && p.Meet.StartDate <= today);

    internal static IQueryable<Participation> WhereClubResults(this IQueryable<Participation> participations, string clubSlug, DateTime today) =>
        participations.WhereClubResults(today).Where(p => p.Club!.Slug == clubSlug);
}
