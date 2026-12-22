using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

using static KRAFT.Results.WebApi.Features.Records.RecordSlotRebuilder;

namespace KRAFT.Results.WebApi.Features.Records.ComputeRecords;

internal sealed class RecordSlotResolver(
    ResultsDbContext dbContext,
    RecordReferenceDataCache referenceData,
    ILogger<RecordSlotResolver> logger)
{
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly RecordReferenceDataCache _referenceData = referenceData;
    private readonly ILogger<RecordSlotResolver> _logger = logger;

    // Slots of records the participations already hold are always included, so a rebuild
    // revokes them when the participation lost its valid total or its eligibility.
    internal async Task<IReadOnlyCollection<SlotKey>> ResolveAffectedSlotsAsync(
        IReadOnlyCollection<int> participationIds,
        CancellationToken cancellationToken)
    {
        if (participationIds.Count == 0)
        {
            return [];
        }

        List<Participation> participations = await _dbContext.Set<Participation>()
            .AsNoTracking()
            .Include(p => p.Meet)
            .Include(p => p.Athlete)
                .ThenInclude(a => a.Bans)
            .Include(p => p.Attempts)
            .Include(p => p.AgeCategory)
            .AsSingleQuery()
            .Where(p => participationIds.Contains(p.ParticipationId))
            .ToListAsync(cancellationToken);

        List<Era> eras = await _referenceData.GetErasAsync(cancellationToken);
        Dictionary<string, int> slugToIdMap =
            await _referenceData.GetAgeCategorySlugMapAsync(cancellationToken);

        HashSet<SlotKey> slots = [];

        foreach (Participation participation in participations)
        {
            slots.UnionWith(DetermineEligibleSlots(participation, eras, slugToIdMap));
        }

        List<SlotKey> heldSlots = await _dbContext.Set<Record>()
            .AsNoTracking()
            .Where(r => r.Attempt != null)
            .Where(r => participationIds.Contains(r.Attempt!.ParticipationId))
            .Select(r => new SlotKey(r.EraId, r.AgeCategoryId, r.WeightCategoryId, r.RecordCategoryId, r.IsRaw))
            .Distinct()
            .ToListAsync(cancellationToken);

        slots.UnionWith(heldSlots);

        return slots;
    }

    private static List<SlotKey> DetermineAffectedSlots(
        Participation participation,
        Meet meet,
        Era era,
        Dictionary<string, int> slugToIdMap)
    {
        Athlete athlete = participation.Athlete;
        DateOnly meetDate = DateOnly.FromDateTime(meet.StartDate);
        string biologicalSlug = AgeCategory.ResolveSlug(athlete.DateOfBirth, meetDate);
        IReadOnlyList<string> cascadeSlugs =
            AgeCategory.GetCascadeSlugs(biologicalSlug);

        List<int> cascadeAgeCategoryIds = [];

        foreach (string cascadeSlug in cascadeSlugs)
        {
            if (slugToIdMap.TryGetValue(cascadeSlug, out int ageCategoryId))
            {
                cascadeAgeCategoryIds.Add(ageCategoryId);
            }
        }

        IReadOnlyList<Discipline> requiredDisciplines = meet.Category.GetDisciplines();

        List<RecordCategory> applicableCategories = [];

        foreach (Discipline discipline in requiredDisciplines)
        {
            RecordCategory category = meet.Category.MapDisciplineToRecordCategory(discipline);

            if (category != RecordCategory.None)
            {
                applicableCategories.Add(category);

                RecordCategory? singleLiftCategory = category switch
                {
                    RecordCategory.Bench => RecordCategory.BenchSingle,
                    RecordCategory.Deadlift => RecordCategory.DeadliftSingle,
                    _ => null,
                };

                if (singleLiftCategory is not null)
                {
                    applicableCategories.Add(singleLiftCategory.Value);
                }
            }
        }

        if (requiredDisciplines.Count > 1 && participation.Total > 0)
        {
            applicableCategories.Add(RecordCategory.Total);
        }

        List<SlotKey> affectedSlots = [];

        foreach (RecordCategory category in applicableCategories)
        {
            foreach (int ageCategoryId in cascadeAgeCategoryIds)
            {
                affectedSlots.Add(new SlotKey(
                    era.EraId,
                    ageCategoryId,
                    participation.WeightCategoryId,
                    category,
                    meet.IsRaw));
            }
        }

        return affectedSlots;
    }

    private List<SlotKey> DetermineEligibleSlots(
        Participation participation,
        List<Era> eras,
        Dictionary<string, int> slugToIdMap)
    {
        Meet meet = participation.Meet;
        Athlete athlete = participation.Athlete;
        DateOnly meetDate = DateOnly.FromDateTime(meet.StartDate);

        if (!meet.RecordsPossible
            || !meet.PublishedResults
            || !athlete.IsEligibleForRecord(meetDate)
            || athlete.Country != Country.Iceland)
        {
            return [];
        }

        Era? era = eras.FirstOrDefault(
            e => e.StartDate <= meetDate && e.EndDate >= meetDate);

        if (era is null)
        {
            _logger.LogWarning(
                "No era found for meet date {MeetDate} (ParticipationId: {ParticipationId})",
                meetDate,
                participation.ParticipationId);
            return [];
        }

        if (!HasValidTotal(participation, meet))
        {
            return [];
        }

        return DetermineAffectedSlots(participation, meet, era, slugToIdMap);
    }
}
