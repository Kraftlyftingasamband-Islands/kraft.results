using KRAFT.Results.WebApi.Features.Athletes.Bans.Add;
using KRAFT.Results.WebApi.Features.Athletes.Bans.Correct;
using KRAFT.Results.WebApi.Features.Athletes.Bans.GetEntries;
using KRAFT.Results.WebApi.Features.Athletes.Bans.Remove;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetState;
using KRAFT.Results.WebApi.Features.Athletes.Claims.Request;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Add;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Correct;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.GetEntries;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Remove;
using KRAFT.Results.WebApi.Features.Athletes.Create;
using KRAFT.Results.WebApi.Features.Athletes.Delete;
using KRAFT.Results.WebApi.Features.Athletes.Get;
using KRAFT.Results.WebApi.Features.Athletes.GetDetails;
using KRAFT.Results.WebApi.Features.Athletes.GetEditDetails;
using KRAFT.Results.WebApi.Features.Athletes.GetKennitala;
using KRAFT.Results.WebApi.Features.Athletes.GetOverview;
using KRAFT.Results.WebApi.Features.Athletes.GetParticipations;
using KRAFT.Results.WebApi.Features.Athletes.GetPersonalBests;
using KRAFT.Results.WebApi.Features.Athletes.GetRecords;
using KRAFT.Results.WebApi.Features.Athletes.SetKennitala;
using KRAFT.Results.WebApi.Features.Athletes.Update;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal static class AthleteEndpoints
{
    internal static IEndpointRouteBuilder MapAthleteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/athletes")
            .WithTags("Athletes");

        group.MapCreateAthleteEndpoint();
        group.MapDeleteAthleteEndpoint();
        group.MapGetAthletesEndpoint();
        group.MapGetAthletesOverviewEndpoint();
        group.MapGetAthleteDetailsEndpoint();
        group.MapGetAthleteEditDetailsEndpoint();
        group.MapGetAthletePersonalBestsEndpoint();
        group.MapGetAthleteRecordsEndpoint();
        group.MapGetAthleteParticipationsEndpoint();
        group.MapGetAthleteClubHistoryEndpoint();
        group.MapGetAthleteClubHistoryEntriesEndpoint();
        group.MapAddClubHistoryEntryEndpoint();
        group.MapCorrectClubHistoryEntryEndpoint();
        group.MapRemoveClubHistoryEntryEndpoint();
        group.MapClubHistoryPreviewEndpoints();
        group.MapGetAthleteBansEndpoint();
        group.MapAddBanEndpoint();
        group.MapCorrectBanEndpoint();
        group.MapRemoveBanEndpoint();
        group.MapUpdateAthleteEndpoint();
        group.MapGetAthleteClaimStateEndpoint();
        group.MapRequestAthleteClaimEndpoint();
        group.MapGetAthleteKennitalaEndpoint();
        group.MapSetAthleteKennitalaEndpoint();

        return group;
    }
}
