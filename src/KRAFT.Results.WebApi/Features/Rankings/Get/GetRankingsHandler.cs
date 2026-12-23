using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Rankings.Get;

internal sealed class GetRankingsHandler
{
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

        int? year = await rankingYear.ResolveAsync(_dbContext, _timeProvider.GetUtcNow().UtcDateTime.Date, cancellationToken);

        List<RankingRow> rows = await _dbContext.Set<Participation>()
            .Ranked(discipline, year, equipmentType, gender)
            .ToRankingRowsAsync(cancellationToken);

        List<RankedRow> ranked = rows.RankBestPerAthlete(discipline);

        List<RankingEntry> items = ranked
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => r.ToEntry(discipline))
            .ToList();

        return new RankingsResponse(new PagedResponse<RankingEntry>(items, page, pageSize, ranked.Count), year);
    }
}
