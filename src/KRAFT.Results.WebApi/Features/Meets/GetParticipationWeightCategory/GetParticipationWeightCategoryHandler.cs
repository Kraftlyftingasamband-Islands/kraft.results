using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Meets.GetParticipationWeightCategory;

internal sealed class GetParticipationWeightCategoryHandler(ParticipationDetailsRules rules)
{
    private readonly ParticipationDetailsRules _rules = rules;

    public async Task<Result<ParticipationWeightCategory>> Handle(
        int meetId,
        int participationId,
        decimal bodyWeight,
        string? ageCategorySlug,
        CancellationToken cancellationToken)
    {
        Participation? participation = await _rules.FindParticipationAsync(meetId, participationId, cancellationToken);

        if (participation is null)
        {
            return MeetErrors.ParticipationNotFound;
        }

        Result<BodyWeight> bodyWeightResult = BodyWeight.Create(bodyWeight);

        if (bodyWeightResult.IsFailure)
        {
            return bodyWeightResult.Error;
        }

        Result<AgeCategory> ageCategoryResult = await _rules.ResolveAgeCategoryAsync(participation, ageCategorySlug, cancellationToken);

        if (ageCategoryResult.IsFailure)
        {
            return ageCategoryResult.Error;
        }

        Result<WeightCategory> weightCategoryResult = await _rules.ResolveWeightCategoryAsync(
            participation,
            bodyWeightResult.FromResult(),
            ageCategoryResult.FromResult(),
            cancellationToken);

        if (weightCategoryResult.IsFailure)
        {
            return weightCategoryResult.Error;
        }

        return new ParticipationWeightCategory(weightCategoryResult.FromResult().Title);
    }
}
