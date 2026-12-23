using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Participations;

namespace KRAFT.Results.WebApi.Features.Rankings.GetMap;

internal sealed class GetRankingMapHandler
{
    private readonly ResultsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public GetRankingMapHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<Result<RankingMapResponse>> Handle(
        RankingDiscipline discipline,
        RankingYear rankingYear,
        string? equipmentType,
        string? gender,
        CancellationToken cancellationToken)
    {
        bool? isClassic = equipmentType?.Trim().ToLowerInvariant() switch
        {
            "classic" => true,
            "equipped" => false,
            _ => null,
        };

        if (isClassic is null)
        {
            return RankingErrors.MapNeedsEquipment;
        }

        int? year = await rankingYear.ResolveAsync(_dbContext, _timeProvider.GetUtcNow().UtcDateTime.Date, cancellationToken);

        List<RankingRow> rows = await _dbContext.Set<Participation>()
            .Ranked(discipline, year, isClassic.Value ? "classic" : "equipped", gender)
            .ToRankingRowsAsync(cancellationToken);

        IReadOnlyList<RankingMapGender> genders = RankingMap.Build(
            rows.RankBestPerAthlete(discipline),
            discipline,
            isClassic.Value,
            allYears: year is null);

        return new RankingMapResponse(genders, year);
    }
}
