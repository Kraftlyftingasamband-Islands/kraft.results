using System.Linq.Expressions;

using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Clubs;

internal static class ClubResults
{
    // A club's results are the participations recorded for it at the time of the meet, with at least
    // one attempt, in a started meet with published results (DOMAIN.md § Club results and seasons).
    internal static Expression<Func<Participation, bool>> Of(string clubSlug, DateTime today) =>
        p => p.Club != null && p.Club.Slug == clubSlug
            && p.Attempts.Count > 0
            && p.Meet.PublishedResults
            && p.Meet.StartDate <= today;
}
