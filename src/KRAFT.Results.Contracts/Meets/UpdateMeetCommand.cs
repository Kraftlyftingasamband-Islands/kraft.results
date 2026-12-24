using System.ComponentModel.DataAnnotations;

namespace KRAFT.Results.Contracts.Meets;

public sealed record class UpdateMeetCommand(
    [MaxLength(100, ErrorMessage = "Nafn má ekki vera lengra en 100 stafir")]
    string Title,
    DateOnly StartDate,
    int? MeetTypeId,
    DateOnly? EndDate = null,
    bool CalcPlaces = true,
    [MaxLength(8000, ErrorMessage = "Texti má ekki vera lengri en 8000 stafir")]
    string? Text = null,
    [MaxLength(50, ErrorMessage = "Staðsetning má ekki vera lengri en 50 stafir")]
    string? Location = null,
    bool PublishedResults = true,
    int ResultModeId = 1,
    bool PublishedInCalendar = true,
    bool IsInTeamCompetition = false,
    bool ShowTeamPoints = true,
    bool RecordsPossible = true,
    bool IsRaw = false,
    bool IsInternational = false,
    DateOnly? RegistrationOpensOn = null,
    bool IsChampionship = false,
    MeetAgeGroups AgeGroups = MeetAgeGroups.None);
