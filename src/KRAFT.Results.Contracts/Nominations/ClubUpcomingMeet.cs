using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Contracts.Nominations;

// A meet on "Mitt félag": open for registration, or not yet started with lifters the club registered.
// WaitingRequestCount counts the club's lifters' requests still waiting for an answer.
// ClassesChangeable says whether the club may still change registered lifters' classes today.
public sealed record class ClubUpcomingMeet(
    string Slug,
    string Title,
    DateOnly StartDate,
    NominationWindow Window,
    RegistrationDeadlines Deadlines,
    int RegisteredCount,
    bool ClassesChangeable,
    int WaitingRequestCount);
