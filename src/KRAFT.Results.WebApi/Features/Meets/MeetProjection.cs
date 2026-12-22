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
    int ParticipantCount)
{
    internal MeetSummary ToMeetSummary(DateOnly today) =>

        // IsRaw (entity) maps to IsClassic (contract): raw powerlifting = equipment-free = classic style.
        // An unset end date is stored as 0001-01-01 or as the start date; both mean a one-day meet.
        new(
            Slug,
            Title,
            Location,
            StartDate,
            EndDate > StartDate ? EndDate : null,
            Category.ToDisplayName(),
            Category.ToShortDisplayName(),
            IsRaw,
            IsInternational,
            StartDate > today,
            ParticipantCount);
}
