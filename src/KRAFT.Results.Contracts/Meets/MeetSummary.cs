namespace KRAFT.Results.Contracts.Meets;

public sealed record class MeetSummary(
    string Slug,
    string Title,
    string? Location,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Category,
    string TypeShortName,
    bool IsClassic,
    bool IsInternational,
    bool IsUpcoming,
    bool IsOngoing,
    int ParticipantCount,
    MeetAgeGroups AgeGroups,
    bool IsRegistrationOpen,
    bool ShowsRegistrations);
