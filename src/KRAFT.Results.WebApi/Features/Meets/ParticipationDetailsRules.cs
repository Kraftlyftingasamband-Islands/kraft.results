using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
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

        IReadOnlyList<string> eligibleSlugs = AgeCategory.ResolveEligibleSlugs(
            participation.Athlete.DateOfBirth,
            DateOnly.FromDateTime(participation.Meet.StartDate));

        if (!eligibleSlugs.Contains(ageCategorySlug))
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
}
