using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Enums;

namespace KRAFT.Results.WebApi.Features.Meets;

internal static class ParticipationDisplayTotal
{
    // The shown total is rebuilt from the best good attempt per discipline so it always agrees with
    // the attempts on screen; a stored total of 0 (bombed out or not finished) stays 0.
    internal static decimal Compute(MeetCategory category, decimal storedTotal, IEnumerable<MeetAttempt> attempts)
    {
        if (storedTotal == 0)
        {
            return 0m;
        }

        IReadOnlyList<Discipline> disciplines = category.GetDisciplines();
        List<MeetAttempt> attemptList = attempts.ToList();
        decimal total = 0m;

        foreach (Discipline discipline in disciplines)
        {
            decimal best = attemptList
                .Where(a => a.Discipline == discipline && a.IsGood)
                .Select(a => a.Weight)
                .DefaultIfEmpty(0m)
                .Max();

            if (disciplines.Count > 1 && best == 0)
            {
                return 0m;
            }

            total += best;
        }

        return total;
    }
}
