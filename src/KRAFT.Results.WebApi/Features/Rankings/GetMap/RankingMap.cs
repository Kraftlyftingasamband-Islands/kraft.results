using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Rankings.GetMap;

internal static class RankingMap
{
    // Keeps the all-years map readable; the list still reaches every lifter.
    internal const int AllYearsCap = 200;

    private const decimal AxisStep = 10;

    private static readonly int[] TotalTargets = [40, 60, 80, 100];

    // A single lift scores about a third of a total's points, so its lines sit lower.
    private static readonly int[] SingleLiftTargets = [20, 30, 40];

    private static readonly string[] GenderOrder = ["f", "m"];

    internal static IReadOnlyList<RankingMapGender> Build(
        IEnumerable<RankedRow> ranked,
        RankingDiscipline discipline,
        bool isClassic,
        bool allYears)
    {
        // DOMAIN.md § Unknown body weights: such a result has no place on a body-weight axis.
        IEnumerable<RankedRow> plotted = ranked
            .Where(r => r.Row.ShowBodyWeight)
            .OrderBy(r => r.Rank);

        if (allYears)
        {
            plotted = plotted.Take(AllYearsCap);
        }

        List<RankedRow> dots = plotted.ToList();

        return GenderOrder
            .Select(gender => (Gender: gender, Rows: dots.Where(r => r.Row.Gender == gender).ToList()))
            .Where(x => x.Rows.Count > 0)
            .Select(x => new RankingMapGender(
                x.Gender,
                x.Rows.Select(r => ToDot(r, discipline)).ToList(),
                Lines(x.Rows, Gender.Parse(x.Gender), discipline, isClassic)))
            .ToList();
    }

    private static RankingMapDot ToDot(RankedRow ranked, RankingDiscipline discipline) => new(
        ranked.Rank,
        ranked.Row.AthleteName,
        ranked.Row.AthleteSlug,
        ranked.Row.Result(discipline),
        ranked.Row.BodyWeight,
        ranked.Points);

    private static List<EqualPointsLine> Lines(
        List<RankedRow> rows,
        Gender gender,
        RankingDiscipline discipline,
        bool isClassic)
    {
        decimal lowest = rows.Min(r => r.Row.BodyWeight);
        decimal highest = rows.Max(r => r.Row.BodyWeight);
        decimal from = Math.Floor(lowest / AxisStep) * AxisStep;
        decimal to = Math.Ceiling(highest / AxisStep) * AxisStep;

        // One body weight alone gives no sense of scale, so the range widens around it.
        if (lowest == highest)
        {
            from -= AxisStep;
            to += AxisStep;
        }

        from = Math.Max(from, IpfPoints.MinimumBodyWeight(gender));

        // DOMAIN.md § Rankings: squat and deadlift are scored with the powerlifting formula.
        MeetCategory category = discipline == RankingDiscipline.Bench ? MeetCategory.Benchpress : MeetCategory.Powerlifting;
        int[] targets = discipline is RankingDiscipline.Squat or RankingDiscipline.Deadlift ? SingleLiftTargets : TotalTargets;

        return targets
            .Select(points => new EqualPointsLine(
                points,
                Path(from, to, bodyWeight => IpfPoints.LiftFor(isClassic, gender, category, bodyWeight, points))))
            .ToList();
    }

    private static List<EqualPointsLinePoint> Path(decimal from, decimal to, Func<decimal, decimal> liftAt)
    {
        List<EqualPointsLinePoint> path = [];

        for (decimal bodyWeight = from; bodyWeight <= to; bodyWeight++)
        {
            path.Add(new EqualPointsLinePoint(bodyWeight, Math.Round(liftAt(bodyWeight), 2)));
        }

        return path;
    }
}
