using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Nominations;

// What the registration rules read from a meet (DOMAIN.md § Registration).
internal sealed record class NominationMeet(
    int MeetId,
    DateOnly StartDate,
    bool IsChampionship,
    bool IsInternational,
    MeetAgeGroups AgeGroups,
    DateOnly? RegistrationOpensOn,
    DateOnly LastDay)
{
    // KRAFT's competition regulation, article 3: 1 month in a club before a meet, 3 before a championship.
    internal DateOnly MemberRequiredFrom => StartDate.AddMonths(IsChampionship ? -3 : -1);

    internal RegistrationDeadlines Deadlines => RegistrationDeadlines.For(StartDate);

    internal NominationWindow WindowOn(DateOnly today)
    {
        if (IsInternational || RegistrationOpensOn is not DateOnly opensOn)
        {
            return NominationWindow.NotTaken;
        }

        if (today < opensOn)
        {
            return NominationWindow.NotOpenYet;
        }

        return IsAfterDeadlineOn(today) ? NominationWindow.Closed : NominationWindow.Open;
    }

    internal Error? WindowErrorOn(DateOnly today) =>
        WindowOn(today) switch
        {
            NominationWindow.NotTaken => NominationErrors.MeetTakesNoRegistrations,
            NominationWindow.NotOpenYet => NominationErrors.RegistrationNotOpen,
            NominationWindow.Closed => NominationErrors.RegistrationClosed,
            _ => null,
        };

    // A global admin registers from the opening day through the meet's last day (DOMAIN.md § Registration).
    internal Error? GlobalAdminWindowErrorOn(DateOnly today) =>
        WindowOn(today) switch
        {
            NominationWindow.NotTaken => NominationErrors.MeetTakesNoRegistrations,
            NominationWindow.NotOpenYet => NominationErrors.RegistrationNotOpen,
            _ when today > LastDay => NominationErrors.RegistrationClosed,
            _ => null,
        };

    internal bool IsAfterDeadlineOn(DateOnly today) => today > Deadlines.RegistrationCloses;

    // Weight classes and age categories may change through the 14th day before the meet, that day included.
    internal bool AcceptsChangesOn(DateOnly today) => today <= Deadlines.WeightClassChangesClose;

    // A registration can be withdrawn until the meet starts.
    internal bool HasStartedOn(DateOnly today) => today >= StartDate;
}
