namespace KRAFT.Results.WebApi.Features.Platforms;

internal sealed record class PreparationLifterRow(int AthleteId, string Slug, string Name, LifterClass Class, int? LotNo, int? LiftingGroupId);
