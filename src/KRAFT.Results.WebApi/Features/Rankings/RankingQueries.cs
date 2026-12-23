using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Rankings;

internal static class RankingQueries
{
    private static readonly MeetCategory[] BenchMeetCategories =
        [MeetCategory.Powerlifting, MeetCategory.Benchpress, MeetCategory.PushPull];

    private static readonly MeetCategory[] SquatMeetCategories =
        [MeetCategory.Powerlifting];

    private static readonly MeetCategory[] DeadliftMeetCategories =
        [MeetCategory.Powerlifting, MeetCategory.Deadlift];

    // An unknown equipment type or gender leaves that filter off.
    internal static IQueryable<Participation> Ranked(
        this IQueryable<Participation> participations,
        RankingDiscipline discipline,
        int? year,
        string? equipmentType,
        string? gender)
    {
        IQueryable<Participation> query = participations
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

        return query;
    }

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
    internal static List<RankedRow> RankBestPerAthlete(
        this IEnumerable<RankingRow> rows,
        RankingDiscipline discipline) =>
        rows
            .Select(r => (Row: r, Points: r.Points(discipline)))
            .GroupBy(x => x.Row.AthleteId)
            .Select(g => g.OrderByDescending(x => x.Points).First())
            .OrderByDescending(x => x.Points)
            .Select((x, i) => new RankedRow(i + 1, x.Row, x.Points))
            .ToList();
}
