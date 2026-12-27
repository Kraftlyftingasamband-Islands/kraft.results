using KRAFT.Results.Contracts;

namespace KRAFT.Results.WebApi.Features.Meets;

// DOMAIN.md § Result modes: stored places and age class places share this order.
internal static class PlaceOrder
{
    internal static IEnumerable<T> OrderByPlace<T>(
        this IEnumerable<T> source,
        Func<T, decimal> total,
        Func<T, decimal> bodyWeight,
        Func<T, int> lotNo,
        Func<T, DateTime?> totalCompletedAt) =>
        source
            .OrderByDescending(total)
            .ThenBy(bodyWeight)
            .GroupBy(item => (Total: total(item), BodyWeight: bodyWeight(item)))
            .SelectMany(tie => OrderTie(tie.ToList(), lotNo, totalCompletedAt));

    // The total is complete at the latest of its lifts' times; each lift's time is that of the earliest
    // good attempt at the lift's best weight. Any missing time makes the whole total's time unknown.
    internal static DateTime? TotalCompletedAt(
        IEnumerable<Discipline> requiredDisciplines,
        IReadOnlyCollection<(Discipline Discipline, short Round, decimal Weight, bool Good, DateTime? JudgedAt)> attempts)
    {
        DateTime? completedAt = null;

        foreach (Discipline discipline in requiredDisciplines)
        {
            List<(short Round, decimal Weight, DateTime? JudgedAt)> good = attempts
                .Where(a => a.Discipline == discipline && a.Round is >= 1 and <= 3 && a.Good)
                .Select(a => (a.Round, a.Weight, a.JudgedAt))
                .ToList();

            if (good.Count == 0)
            {
                return null;
            }

            decimal best = good.Max(a => a.Weight);
            DateTime? liftTime = good
                .Where(a => a.Weight == best)
                .OrderBy(a => a.Round)
                .First()
                .JudgedAt;

            if (liftTime is null)
            {
                return null;
            }

            if (completedAt is null || liftTime > completedAt)
            {
                completedAt = liftTime;
            }
        }

        return completedAt;
    }

    private static IEnumerable<T> OrderTie<T>(
        List<T> tie,
        Func<T, int> lotNo,
        Func<T, DateTime?> totalCompletedAt)
    {
        if (tie.Count > 1 && tie.All(item => totalCompletedAt(item) is not null))
        {
            return tie.OrderBy(item => totalCompletedAt(item)).ThenBy(lotNo);
        }

        return tie.OrderBy(lotNo);
    }
}
