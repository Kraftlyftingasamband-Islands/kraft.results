using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal sealed record class NominationMeetRow(
    int MeetId,
    string Slug,
    string Title,
    DateTime StartDate,
    DateTime EndDate,
    bool IsChampionship,
    bool IsInternational,
    MeetAgeGroups AgeGroups,
    DateOnly? RegistrationOpensOn)
{
    internal MeetDays Days => new(DateOnly.FromDateTime(StartDate), DateOnly.FromDateTime(EndDate));

    internal DateOnly LastDay => Days.LastDay;

    internal NominationMeet ToRules() =>
        new(MeetId, DateOnly.FromDateTime(StartDate), IsChampionship, IsInternational, AgeGroups, RegistrationOpensOn, LastDay);
}
