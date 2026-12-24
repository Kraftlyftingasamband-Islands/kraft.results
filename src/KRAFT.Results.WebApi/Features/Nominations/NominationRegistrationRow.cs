using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal sealed record class NominationRegistrationRow(
    int NominationId,
    int AthleteId,
    string AgeCategorySlug,
    int WeightCategoryId,
    string WeightCategory,
    bool RegisteredAfterDeadline,
    bool HasBoardExemption,
    bool HasParticipation)
{
    // Worked out on every read, so a new ban, a corrected club date or a moved meet shows at once.
    internal NominationMarks Marks(NominationMeet meet, NominationCandidate candidate, bool marksAbsentees)
    {
        NominationCheck check = NominationRules.Check(meet, candidate);

        return new NominationMarks(
            RegisteredAfterDeadline,
            HasBoardExemption,
            !candidate.HasKennitala,
            [.. check.Ineligibility(HasBoardExemption).Select(e => e.Code)],
            check.JoinedOn,
            check.MemberRequiredFrom,
            marksAbsentees && !HasParticipation);
    }
}
