namespace KRAFT.Results.Contracts.Meets;

// A null AgeCategorySlug keeps the stored age category. A null ClubId records no club at a national meet and keeps
// the stored club at an international meet.
public sealed record class UpdateParticipationCommand(decimal BodyWeight, int? ClubId, string? AgeCategorySlug);
