using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Rankings;

internal static class RankingQueries
{
    internal static Task<List<RankingRow>> ToRankingRowsAsync(
        this IQueryable<Participation> participations,
        CancellationToken cancellationToken) =>
        participations
            .Select(p => new RankingRow(
                p.AthleteId,
                p.Athlete.Firstname + " " + p.Athlete.Lastname,
                p.Athlete.Slug,
                p.Athlete.ProfileImageFilename,
                p.Club != null ? p.Club.TitleShort : null,
                p.Athlete.DateOfBirth,
                p.Athlete.Gender.Value,
                p.Squat,
                p.Benchpress,
                p.Deadlift,
                p.Total,
                p.Weight.Value,
                p.Meet.ShowBodyWeight,
                p.Meet.IsRaw,
                p.Meet.Slug,
                p.Meet.Title,
                p.Meet.StartDate))
            .ToListAsync(cancellationToken);

    // Each athlete appears once, with the result that scores the most points.
    internal static List<RankingEntry> RankBestPerAthlete(
        this IEnumerable<RankingRow> rows,
        RankingDiscipline discipline) =>
        rows
            .Select(r => (Row: r, Points: r.Points(discipline)))
            .GroupBy(x => x.Row.AthleteId)
            .Select(g => g.OrderByDescending(x => x.Points).First())
            .OrderByDescending(x => x.Points)
            .Select((x, i) => x.Row.ToEntry(i + 1, discipline, x.Points))
            .ToList();
}
