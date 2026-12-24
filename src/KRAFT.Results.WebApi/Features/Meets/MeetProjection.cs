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
    int ParticipantCount,
    MeetAgeGroups AgeGroups)
{
    // An unset end date is stored as 0001-01-01 or as the start date; both mean a one-day meet.
    private DateOnly LastDay => EndDate > StartDate ? EndDate : StartDate;

    // IsRaw (entity) maps to IsClassic (contract): raw powerlifting = equipment-free = classic style.
    // DOMAIN.md § Upcoming flag and § Ongoing meet.
    internal MeetSummary ToMeetSummary(DateOnly today) =>
        new(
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
            ParticipantCount,
            AgeGroups);
}
