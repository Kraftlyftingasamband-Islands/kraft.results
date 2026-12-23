using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Rankings.Get;

internal sealed class GetRankingsHandler
{
    private static readonly MeetCategory[] BenchMeetCategories =
        [MeetCategory.Powerlifting, MeetCategory.Benchpress, MeetCategory.PushPull];

    private static readonly MeetCategory[] SquatMeetCategories =
        [MeetCategory.Powerlifting];

    private static readonly MeetCategory[] DeadliftMeetCategories =
        [MeetCategory.Powerlifting, MeetCategory.Deadlift];

    private readonly ResultsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public GetRankingsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<RankingsResponse> Handle(
        RankingDiscipline discipline,
        RankingYear rankingYear,
        string? equipmentType,
        string? gender,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        int? year = rankingYear switch
        {
            RankingYear.Specific specific => specific.Year,
            RankingYear.Season => await SeasonYear.ChooseAsync(
                _dbContext, _timeProvider.GetUtcNow().UtcDateTime.Date, cancellationToken),
            _ => null,
        };

        IQueryable<Participation> query = _dbContext.Set<Participation>()
            .Where(p => !p.Disqualified)
            .Where(p => p.Meet.PublishedResults)
            .Where(p => p.Athlete.Country == Country.Iceland);

        query = discipline switch
        {
            RankingDiscipline.Squat => query
                .Where(p => p.Squat > 0)
                .Where(p => SquatMeetCategories.Contains(p.Meet.Category)),
            RankingDiscipline.Bench => query
                .Where(p => p.Benchpress > 0)
                .Where(p => BenchMeetCategories.Contains(p.Meet.Category)),
            RankingDiscipline.Deadlift => query
                .Where(p => p.Deadlift > 0)
                .Where(p => DeadliftMeetCategories.Contains(p.Meet.Category)),
            _ => query
                .Where(p => p.Total > 0)
                .Where(p => p.Meet.Category == MeetCategory.Powerlifting),
        };

        if (year is not null)
        {
            query = query.Where(p => p.Meet.StartDate.Year == year);
        }

        if (equipmentType is not null)
        {
            query = equipmentType.ToLowerInvariant() switch
            {
                "classic" => query.Where(p => p.Meet.IsRaw),
                "equipped" => query.Where(p => !p.Meet.IsRaw),
                _ => query,
            };
        }

        if (gender is not null)
        {
            string genderLower = gender.ToLowerInvariant();
            if (genderLower is "m" or "f")
            {
                query = query.Where(p => p.Athlete.Gender == Gender.Parse(genderLower));
            }
        }

        List<RankingRow> rows = await query.ToRankingRowsAsync(cancellationToken);
        List<RankingEntry> ranked = rows.RankBestPerAthlete(discipline);

        List<RankingEntry> items = ranked
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new RankingsResponse(new PagedResponse<RankingEntry>(items, page, pageSize, ranked.Count), year);
    }
}
