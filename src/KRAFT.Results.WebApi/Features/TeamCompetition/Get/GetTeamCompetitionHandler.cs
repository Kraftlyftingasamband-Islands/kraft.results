using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;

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
        DateTime today = DateTime.UtcNow.Date;

        List<TeamPointRow> rows = await TeamPointRows.ForYearsAsync(_dbContext, [year], cancellationToken);

        var meets = await _dbContext.Set<Meet>()
            .Where(m => m.IsInTeamCompetition)
            .Where(m => m.StartDate.Year == year)
            .OrderBy(m => m.StartDate)
            .ThenBy(m => m.MeetId)
            .Select(m => new
            {
                m.MeetId,
                m.Slug,
                m.Title,
                m.StartDate,
                IsSelectable = m.PublishedResults && m.Participations.Any(p => p.Attempts.Count > 0),
            })
            .ToListAsync(cancellationToken);

        HashSet<int> finalYears = await FinalTeamCompetitionSeason.YearsAsync(_dbContext, [year], today, cancellationToken);

        return TeamCompetitionRace.Build(
            year,
            finalYears.Contains(year),
            meets.Select(m => new RaceMeet(m.MeetId, m.Slug, m.Title, DateOnly.FromDateTime(m.StartDate), m.IsSelectable)).ToList(),
            rows);
    }
}
