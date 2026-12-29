using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.WebApi.Features.Meets;

// When the public sees a meet's registrations (DOMAIN.md § Registration vs competitor count): hidden from the
// opening day through the day registration closes, listed after it until the meet has actual results.
internal sealed record class MeetRegistrationWindow(DateOnly StartDate, DateOnly? RegistrationOpensOn)
{
    internal bool IsOpenOn(DateOnly today) =>
        RegistrationOpensOn is DateOnly opensOn
        && opensOn <= today
        && today <= RegistrationDeadlines.For(StartDate).RegistrationCloses;

    // Opened on or before today and closed before it; an opening date still ahead has not closed anything.
    internal bool HasClosedBy(DateOnly today) =>
        RegistrationOpensOn is DateOnly opensOn
        && opensOn <= today
        && today > RegistrationDeadlines.For(StartDate).RegistrationCloses;

    internal bool ShowsRegistrationsOn(DateOnly today, bool hasResults) =>
        RegistrationOpensOn is not null
        && today > RegistrationDeadlines.For(StartDate).RegistrationCloses
        && !hasResults;
}
