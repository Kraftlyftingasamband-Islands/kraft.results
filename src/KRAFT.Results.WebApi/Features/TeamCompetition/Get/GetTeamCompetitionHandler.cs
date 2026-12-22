using KRAFT.Results.Contracts.TeamCompetition;

using static KRAFT.Results.WebApi.Features.TeamCompetition.TeamStandingsBuilder;

namespace KRAFT.Results.WebApi.Features.TeamCompetition.Get;

internal sealed class GetTeamCompetitionHandler
{
    private readonly ResultsDbContext _dbContext;

    public GetTeamCompetitionHandler(ResultsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TeamCompetitionResponse> Handle(int year, CancellationToken cancellationToken)
    {
        List<TeamPointRow> rows = await TeamPointRows.ForYearsAsync(_dbContext, [year], cancellationToken);

        TeamStandingsTables tables = BuildTables(year, rows);

        return new TeamCompetitionResponse(year, tables.IsGenderSplit, tables.Women, tables.Men, tables.Combined);
    }
}
