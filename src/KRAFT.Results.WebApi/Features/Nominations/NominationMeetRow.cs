using KRAFT.Results.Contracts.Meets;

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
    // The end date, or the start date when the end date is unset (DOMAIN.md § Ongoing meet).
    internal DateOnly LastDay => DateOnly.FromDateTime(EndDate > StartDate ? EndDate : StartDate);

    internal NominationMeet ToRules() =>
        new(MeetId, DateOnly.FromDateTime(StartDate), IsChampionship, IsInternational, AgeGroups, RegistrationOpensOn);
}
