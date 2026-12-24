using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Contracts.Nominations;

// A club's registrations for a meet, its lifters' waiting requests and the club's other lifters (DOMAIN.md § Registration).
public sealed record class MeetNominations(
    string MeetSlug,
    string MeetTitle,
    DateOnly StartDate,
    bool IsChampionship,
    MeetAgeGroups AgeGroups,
    DateOnly? RegistrationOpensOn,
    RegistrationDeadlines Deadlines,
    NominationWindow Window,
    bool CanWithdraw,
    string ClubSlug,
    string ClubTitle,
    IReadOnlyList<RegisteredLifter> Registered,
    IReadOnlyList<ClubLifter> Others,
    IReadOnlyList<RemovedLifter> Removed,
    IReadOnlyList<NominationRequest> Requests);
