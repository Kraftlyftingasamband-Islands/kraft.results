using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets;

// The rules a corrected body weight and age category follow, shared by the update and the read-only class lookup so
// the lookup returns the class the update would set (DOMAIN.md § Correcting a participation).
internal sealed class ParticipationDetailsRules(ResultsDbContext dbContext, WeightCategoryResolver weightCategoryResolver)
{
    private readonly ResultsDbContext _dbContext = dbContext;
    private readonly WeightCategoryResolver _weightCategoryResolver = weightCategoryResolver;

    public Task<Participation?> FindParticipationAsync(int meetId, int participationId, CancellationToken cancellationToken) =>
        _dbContext.Set<Participation>()
            .Include(p => p.Meet)
            .Include(p => p.Athlete)
            .Include(p => p.AgeCategory)
            .Include(p => p.WeightCategory)
            .FirstOrDefaultAsync(
                p => p.ParticipationId == participationId && p.MeetId == meetId,
                cancellationToken);

    public async Task<Result<AgeCategory>> ResolveAgeCategoryAsync(
        Participation participation,
        string? ageCategorySlug,
        CancellationToken cancellationToken)
    {
        if (ageCategorySlug is null || ageCategorySlug == participation.AgeCategory.Slug)
        {
            return participation.AgeCategory;
        }

        AgeCategory? ageCategory = await _dbContext.Set<AgeCategory>()
            .FirstOrDefaultAsync(ac => ac.Slug == ageCategorySlug, cancellationToken);

        if (ageCategory is null)
        {
            return MeetErrors.AgeCategoryNotFound;
        }

        IReadOnlyList<string> allowedSlugs = AgeCategory.ResolveAllowedSlugs(
            participation.Athlete.DateOfBirth,
            DateOnly.FromDateTime(participation.Meet.StartDate),
            participation.Meet.AgeGroups);

        if (!allowedSlugs.Contains(ageCategorySlug))
        {
            return MeetErrors.AgeCategoryNotEligible;
        }

        return ageCategory;
    }

    public async Task<Result<WeightCategory>> ResolveWeightCategoryAsync(
        Participation participation,
        BodyWeight bodyWeight,
        AgeCategory ageCategory,
        CancellationToken cancellationToken)
    {
        // A stored class that no current rule gives is kept until the body weight or age category changes.
        if (bodyWeight.Value == participation.Weight.Value && ageCategory.AgeCategoryId == participation.AgeCategoryId)
        {
            return participation.WeightCategory;
        }

        WeightCategory? weightCategory = await _weightCategoryResolver.ResolveAsync(
            participation.Meet.StartDate,
            participation.Athlete.Gender,
            ageCategory.Slug ?? string.Empty,
            bodyWeight.Value,
            cancellationToken);

        if (weightCategory is null)
        {
            return MeetErrors.NoMatchingWeightCategory;
        }

        return weightCategory;
    }

    // Sets a corrected body weight and age category with the class they give. A lifter weighed in from a registration
    // stays in the registered class (IPF technical rules § 5).
    public async Task<Result> ChangeDetailsAsync(
        Participation participation,
        BodyWeight bodyWeight,
        AgeCategory ageCategory,
        string modifiedBy,
        CancellationToken cancellationToken)
    {
        Result<WeightCategory> weightCategoryResult = await ResolveWeightCategoryAsync(participation, bodyWeight, ageCategory, cancellationToken);

        if (weightCategoryResult.IsFailure)
        {
            return Result.Failure(weightCategoryResult.Error);
        }

        WeightCategory weightCategory = weightCategoryResult.FromResult();
        bool detailsChange = bodyWeight.Value != participation.Weight.Value || ageCategory.AgeCategoryId != participation.AgeCategoryId;

        if (detailsChange)
        {
            Nomination? nomination = await _dbContext.ActiveNominations()
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.ParticipationId == participation.ParticipationId, cancellationToken);

            if (nomination is not null && !nomination.Admits(weightCategory))
            {
                return MeetErrors.OutsideRegisteredWeightClass;
            }
        }

        participation.UpdateDetails(bodyWeight, ageCategory.AgeCategoryId, weightCategory.WeightCategoryId, modifiedBy);
        return Result.Success();
    }
}
