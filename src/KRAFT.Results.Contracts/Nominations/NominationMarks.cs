namespace KRAFT.Results.Contracts.Nominations;

// What global admins and the club see on a registration. Ineligibility holds the error code of every rule the
// lifter no longer passes, worked out when read; a rule the board exempted the lifter from is left out.
// DidNotCompete ("Keppti ekki") holds for a registration without a participation once the meet is over and has results.
public sealed record class NominationMarks(
    bool RegisteredAfterDeadline,
    bool HasBoardExemption,
    bool KennitalaMissing,
    IReadOnlyList<string> Ineligibility,
    DateOnly? JoinedOn,
    DateOnly MemberRequiredFrom,
    bool DidNotCompete);
