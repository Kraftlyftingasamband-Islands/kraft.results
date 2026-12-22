using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Index;

// The recent weight categories of one gender's active athletes, ordered by weight.
public sealed record class ActiveAthleteGenderClasses(
    string Gender,
    IReadOnlyList<ActiveAthleteWeightCategory> WeightCategories);
