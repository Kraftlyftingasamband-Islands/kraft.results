namespace KRAFT.Results.Contracts.Meets;

// A null AgeCategorySlug keeps the stored age category. The club comes from the athlete's club history.
public sealed record class UpdateParticipationCommand(decimal BodyWeight, string? AgeCategorySlug);
