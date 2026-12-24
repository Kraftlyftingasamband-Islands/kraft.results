namespace KRAFT.Results.Contracts.Meets;

public sealed record MeetFormInitialValues(
    string Title,
    DateOnly StartDate,
    int MeetTypeId,
    DateOnly? EndDate,
    string? Location,
    string? Text,
    bool CalcPlaces,
    int ResultModeId,
    bool PublishedResults,
    bool PublishedInCalendar,
    bool IsInTeamCompetition,
    bool ShowTeamPoints,
    bool RecordsPossible,
    bool IsRaw,
    bool IsInternational,
    DateOnly? RegistrationOpensOn,
    bool IsChampionship,
    MeetAgeGroups AgeGroups);
