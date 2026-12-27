using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetRegistered;

// A listed lifter's best result in the weight class they are listed under (DOMAIN.md § Registration vs competitor count):
// the sum of the lifts the meet contests, from one earlier participation in a meet that contested them all, in the same
// equipment. The 12 months before the meet hold the current result; without one, the highest older result shows with
// the year it was first reached.
internal static class RegisteredLifterBestResults
{
    private const int CurrentMonths = 12;

    internal static async Task<Dictionary<(int AthleteId, int WeightCategoryId), MeetRegisteredLifterBestResult>> ReadAsync(
        ResultsDbContext dbContext,
        Meet meet,
        IReadOnlyCollection<(int AthleteId, int WeightCategoryId)> lifters,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Discipline> contested = meet.Category.GetDisciplines();
        List<MeetCategory> countedCategories = [.. Enum.GetValues<MeetCategory>().Where(c => contested.All(c.GetDisciplines().Contains))];
        List<int> athleteIds = [.. lifters.Select(l => l.AthleteId).Distinct()];
        List<int> weightCategoryIds = [.. lifters.Select(l => l.WeightCategoryId).Distinct()];

        List<Candidate> candidates = await dbContext.Set<Participation>()
            .AsNoTracking()
            .Where(p => athleteIds.Contains(p.AthleteId))
            .Where(p => weightCategoryIds.Contains(p.WeightCategoryId))
            .Where(p => !p.Disqualified)
            .Where(p => p.Meet.PublishedResults)
            .Where(p => p.Meet.IsRaw == meet.IsRaw)
            .Where(p => p.Meet.StartDate < meet.StartDate)
            .Where(p => countedCategories.Contains(p.Meet.Category))
            .Select(p => new Candidate(p.AthleteId, p.WeightCategoryId, p.Meet.StartDate, p.Squat, p.Benchpress, p.Deadlift, p.Total))
            .ToListAsync(cancellationToken);

        DateTime currentFrom = meet.StartDate.AddMonths(-CurrentMonths);

        return candidates
            .Select(c => ResultOf(meet.Category, contested, c) is decimal value ? new Result(c.AthleteId, c.WeightCategoryId, c.MeetStartDate, value) : null)
            .OfType<Result>()
            .GroupBy(r => (r.AthleteId, r.WeightCategoryId))
            .ToDictionary(g => g.Key, g => Best(g, currentFrom));
    }

    private static MeetRegisteredLifterBestResult Best(IEnumerable<Result> results, DateTime currentFrom)
    {
        List<Result> current = [.. results.Where(r => r.MeetStartDate >= currentFrom)];

        if (current.Count > 0)
        {
            return new MeetRegisteredLifterBestResult(current.Max(r => r.Value), null);
        }

        Result older = results.OrderByDescending(r => r.Value).ThenBy(r => r.MeetStartDate).First();
        return new MeetRegisteredLifterBestResult(older.Value, older.MeetStartDate.Year);
    }

    private static decimal? ResultOf(MeetCategory category, IReadOnlyList<Discipline> contested, Candidate candidate)
    {
        decimal Lift(Discipline discipline) => discipline switch
        {
            Discipline.Squat => candidate.Squat,
            Discipline.Bench => candidate.Benchpress,
            Discipline.Deadlift => candidate.Deadlift,
            _ => 0m,
        };

        if (contested.Any(d => Lift(d) <= 0))
        {
            return null;
        }

        return category == MeetCategory.Powerlifting ? candidate.Total : contested.Sum(Lift);
    }

    private sealed record class Candidate(int AthleteId, int WeightCategoryId, DateTime MeetStartDate, decimal Squat, decimal Benchpress, decimal Deadlift, decimal Total);

    private sealed record class Result(int AthleteId, int WeightCategoryId, DateTime MeetStartDate, decimal Value);
}
