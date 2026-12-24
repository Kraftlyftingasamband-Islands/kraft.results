namespace KRAFT.Results.WebApi.Features.Nominations;

// What the registration rules read about a lifter.
internal sealed record class NominationCandidate(
    DateOnly? DateOfBirth,
    bool HasKennitala,
    IReadOnlyList<NominationClubSpell> ClubHistory,
    IReadOnlyList<NominationBan> Bans,
    bool HasParticipation,
    bool HasActiveNomination);
