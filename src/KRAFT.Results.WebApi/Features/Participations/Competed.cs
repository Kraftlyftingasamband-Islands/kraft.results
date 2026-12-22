using System.Linq.Expressions;

namespace KRAFT.Results.WebApi.Features.Participations;

internal static class Competed
{
    // An athlete competed in a participation with at least one attempt, for any club, in a started
    // meet with published results (DOMAIN.md § Club members and activity).
    internal static Expression<Func<Participation, bool>> On(DateTime today) =>
        p => p.Attempts.Count > 0
            && p.Meet.PublishedResults
            && p.Meet.StartDate <= today;
}
