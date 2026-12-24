using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal sealed record class NominationMeetRow(
    int MeetId,
    string Slug,
    string Title,
    DateTime StartDate,
    bool IsChampionship,
    bool IsInternational,
    MeetAgeGroups AgeGroups,
    DateOnly? RegistrationOpensOn)
{
    internal NominationMeet ToRules() =>
        new(MeetId, DateOnly.FromDateTime(StartDate), IsChampionship, IsInternational, AgeGroups, RegistrationOpensOn);
}
