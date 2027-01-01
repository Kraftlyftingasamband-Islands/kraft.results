using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Athletes.GetParticipations;

internal sealed class GetAthleteParticipationsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<List<AthleteParticipation>> Handle(string slug, CancellationToken cancellationToken)
    {
        List<ParticipationRow> rows = await dbContext.Set<Participation>()
            .AsNoTracking()
            .Where(x => x.Athlete.Slug == slug)
            .Where(x => x.Meet.PublishedResults)
            .OrderBy(x => (int)x.Meet.Category)
            .ThenByDescending(x => x.Meet.StartDate)
            .Select(p => new ParticipationRow(
                p.ParticipationId,
                p.AgeCategory != null && p.AgeCategory.TitleShort != null ? p.AgeCategory.Slug : null,
                p.Athlete.Gender,
                p.Meet,
                p.LiftingGroupId,
                p.Attempts.Count != 0,
                new AthleteParticipation(
                    DateOnly.FromDateTime(p.Meet.StartDate),
                    $"{p.Meet.Title} {p.Meet.StartDate.Year}",
                    p.Meet.Slug,
                    p.Meet.Category.ToDisplayName(),
                    p.Club != null ? p.Club.TitleShort : null,
                    p.Club != null ? p.Club.Slug : null,
                    p.Place,
                    p.WeightCategory.Title,
                    string.Empty,
                    p.Weight.Value,
                    p.Squat,
                    p.Benchpress,
                    p.Deadlift,
                    p.Total,
                    p.Wilks,
                    IpfPoints.Create(p.Meet.IsRaw, p.Athlete.Gender, p.Meet.Category, p.Weight.Value, p.Total),
                    p.Disqualified,
                    p.Meet.IsRaw,
                    Array.Empty<Discipline>())))
            .ToListAsync(cancellationToken);

        Dictionary<int, BodyWeightPrivacy> bodyWeightPrivacy = [];

        foreach (Meet meet in rows.Select(r => r.Meet).DistinctBy(m => m.MeetId))
        {
            bodyWeightPrivacy[meet.MeetId] = await BodyWeightPrivacy.LoadAsync(dbContext, meet, timeProvider, cancellationToken);
        }

        ILookup<int, Discipline> recordDisciplines = await LoadCurrentRecordDisciplinesAsync(slug, cancellationToken);

        return rows
            .Select(row => row.Participation with
            {
                BodyWeight = bodyWeightPrivacy[row.Meet.MeetId].IsPublic(row.LiftingGroupId, row.HasAttempt) ? row.Participation.BodyWeight : null,
                AgeCategory = row.AgeCategorySlug?.ToAgeCategoryLabel(row.Gender) ?? string.Empty,
                CurrentRecordDisciplines = recordDisciplines[row.ParticipationId]
                    .Distinct()
                    .Order()
                    .ToList(),
            })
            .ToList();
    }

    private static Discipline? ToDiscipline(RecordCategory category) =>
        category switch
        {
            RecordCategory.Total => Discipline.None,
            RecordCategory.Squat => Discipline.Squat,
            RecordCategory.Bench or RecordCategory.BenchSingle => Discipline.Bench,
            RecordCategory.Deadlift or RecordCategory.DeadliftSingle => Discipline.Deadlift,
            _ => null,
        };

    private async Task<ILookup<int, Discipline>> LoadCurrentRecordDisciplinesAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        int? currentEraId = (await dbContext.FindCurrentEraAsync(today, cancellationToken))?.EraId;

        var records = await dbContext.Set<Record>()
            .AsNoTracking()
            .Where(r => r.Attempt!.Participation.Athlete.Slug == slug)
            .Where(r => !r.Attempt!.Participation.Disqualified)
            .Where(r => r.IsCurrent)
            .Where(r => r.EraId == currentEraId)
            .Select(r => new { r.Attempt!.ParticipationId, r.RecordCategoryId })
            .Distinct()
            .ToListAsync(cancellationToken);

        return records
            .Select(r => (r.ParticipationId, Discipline: ToDiscipline(r.RecordCategoryId)))
            .Where(r => r.Discipline is not null)
            .ToLookup(r => r.ParticipationId, r => r.Discipline!.Value);
    }

    private sealed record ParticipationRow(
        int ParticipationId,
        string? AgeCategorySlug,
        Gender Gender,
        Meet Meet,
        int? LiftingGroupId,
        bool HasAttempt,
        AthleteParticipation Participation);
}
