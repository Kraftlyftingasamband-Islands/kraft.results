namespace KRAFT.Results.Contracts.Meets;

// The settings a new meet can take over from the newest earlier meet with the same title.
public sealed record EarlierMeet(
    string Title,
    DateOnly StartDate,
    int MeetTypeId,
    int ResultModeId,
    bool IsRaw,
    bool IsInternational,
    bool IsChampionship,
    bool CalcPlaces,
    bool RecordsPossible,
    bool IsInTeamCompetition,
    bool ShowTeamPoints);
