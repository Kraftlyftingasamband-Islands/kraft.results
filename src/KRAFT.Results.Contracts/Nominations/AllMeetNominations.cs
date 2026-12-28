using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Contracts.Nominations;

// Every club's registrations for a meet, for global admins (DOMAIN.md § Registration).
// CanRegister holds from the opening day through the meet's last day.
public sealed record class AllMeetNominations(
    string MeetSlug,
    string MeetTitle,
    DateOnly StartDate,
    bool IsChampionship,
    MeetAgeGroups AgeGroups,
    DateOnly? RegistrationOpensOn,
    RegistrationDeadlines Deadlines,
    NominationWindow Window,
    bool CanRegister,
    IReadOnlyList<AdminRegisteredLifter> Registered,
    IReadOnlyList<NominationRequest> Requests);
