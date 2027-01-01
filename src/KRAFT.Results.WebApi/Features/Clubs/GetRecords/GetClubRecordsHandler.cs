using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.Records;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Clubs.GetRecords;

internal sealed class GetClubRecordsHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<ClubRecords?> Handle(string slug, CancellationToken cancellationToken)
    {
        bool clubExists = await dbContext.Set<Club>().AnyAsync(c => c.Slug == slug, cancellationToken);

        if (!clubExists)
        {
            return null;
        }

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        int? currentEraId = (await dbContext.FindCurrentEraAsync(today, cancellationToken))?.EraId;

        var rows = await dbContext.Set<Record>()
            .AsNoTracking()
            .Where(r => r.Attempt != null && r.Attempt.Participation.Club != null && r.Attempt.Participation.Club.Slug == slug)
            .Where(r => r.IsCurrent)
            .Where(r => r.EraId == currentEraId)
            .Where(r => r.RecordCategoryId != RecordCategory.TotalWilks && r.RecordCategoryId != RecordCategory.TotalIpfPoints)
            .Select(r => new
            {
                r.RecordCategoryId,
                r.WeightCategoryId,
                r.AgeCategoryId,
                r.Weight,
                r.Date,
                IsClassic = r.Attempt!.Participation.Meet.IsRaw,
                MeetSlug = r.Attempt.Participation.Meet.Slug,
                WeightCategory = r.WeightCategory.Title,
                AgeCategorySlug = r.AgeCategory.Slug,
                AgeCategoryTitle = r.AgeCategory.Title,
                AthleteSlug = r.Attempt.Participation.Athlete.Slug,
                AthleteName = r.Attempt.Participation.Athlete.Firstname + " " + r.Attempt.Participation.Athlete.Lastname,
                r.Attempt.Participation.Athlete.ProfileImageFilename,
                r.Attempt.Participation.Athlete.Gender,
            })
            .ToListAsync(cancellationToken);

        List<ClubRecordHolder> holders = rows
            .GroupBy(r => r.AthleteSlug)
            .Select(g => new ClubRecordHolder(
                g.Key,
                g.First().AthleteName,
                g.First().ProfileImageFilename,
                g.Select(r => r.RecordCategoryId.ToBaseLift())
                    .Distinct()
                    .Order()
                    .Select(c => c.ToDisplayName())
                    .ToList(),
                g.OrderByDescending(r => r.IsClassic)
                    .ThenBy(r => r.RecordCategoryId)
                    .ThenBy(r => r.WeightCategoryId)
                    .ThenBy(r => r.AgeCategoryId)
                    .Select(r => new ClubRecord(
                        r.RecordCategoryId.ToDisplayName(),
                        r.IsClassic,
                        r.Weight,
                        r.WeightCategory,
                        DisplayNames.ResolveAgeCategoryLabel(r.AgeCategorySlug, r.AgeCategoryTitle, r.Gender),
                        r.Date,
                        r.MeetSlug))
                    .ToList()))
            .OrderByDescending(h => h.Records.Count)
            .ThenBy(h => h.Name, StringComparer.Ordinal)
            .ToList();

        return new ClubRecords(holders);
    }
}
