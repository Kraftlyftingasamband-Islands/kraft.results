using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.WebApi.Features.Meets;

internal sealed record MeetProjection(
    string Slug,
    string Title,
    string? Location,
    DateOnly StartDate,
    DateOnly EndDate,
    MeetCategory Category,
    bool IsRaw,
    bool IsInternational,
    int ParticipationCount,
    MeetAgeGroups AgeGroups,
    DateOnly? RegistrationOpensOn,
    bool HasResults,
    int RegistrationsWithoutParticipation)
{
    // An unset end date is stored as 0001-01-01 or as the start date; both mean a one-day meet.
    private DateOnly LastDay => EndDate > StartDate ? EndDate : StartDate;

    // IsRaw (entity) maps to IsClassic (contract): raw powerlifting = equipment-free = classic style.
    // DOMAIN.md § Upcoming flag, § Ongoing meet and § Registration vs competitor count.
    internal MeetSummary ToMeetSummary(DateOnly today)
    {
        MeetRegistrationWindow window = new(StartDate, RegistrationOpensOn);
        bool isRegistrationOpen = window.IsOpenOn(today);
        bool showsRegistrations = window.ShowsRegistrationsOn(today, HasResults);

        int participantCount = ParticipationCount;

        if (isRegistrationOpen)
        {
            participantCount = 0;
        }
        else if (showsRegistrations)
        {
            participantCount += RegistrationsWithoutParticipation;
        }

        return new(
            Slug,
            Title,
            Location,
            StartDate,
            LastDay > StartDate ? LastDay : null,
            Category.ToDisplayName(),
            Category.ToShortDisplayName(),
            IsRaw,
            IsInternational,
            StartDate > today,
            StartDate <= today && today <= LastDay,
            participantCount,
            AgeGroups,
            isRegistrationOpen,
            showsRegistrations);
    }
}
