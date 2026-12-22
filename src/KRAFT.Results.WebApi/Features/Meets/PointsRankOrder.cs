namespace KRAFT.Results.WebApi.Features.Meets;

// DOMAIN.md § Best lifter: the meet page's points rank and the dashboard's best lifter share this order.
internal static class PointsRankOrder
{
    internal static IOrderedEnumerable<T> OrderByPointsRank<T>(
        this IEnumerable<T> source,
        Func<T, decimal> points,
        Func<T, decimal> bodyWeight,
        Func<T, int> participationId) =>
        source
            .OrderByDescending(points)
            .ThenBy(bodyWeight)
            .ThenBy(participationId);
}
