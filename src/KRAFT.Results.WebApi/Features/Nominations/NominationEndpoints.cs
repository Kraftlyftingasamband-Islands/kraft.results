using KRAFT.Results.WebApi.Features.Nominations.Approve;
using KRAFT.Results.WebApi.Features.Nominations.Change;
using KRAFT.Results.WebApi.Features.Nominations.ChangeRequest;
using KRAFT.Results.WebApi.Features.Nominations.CheckCandidate;
using KRAFT.Results.WebApi.Features.Nominations.Create;
using KRAFT.Results.WebApi.Features.Nominations.Decline;
using KRAFT.Results.WebApi.Features.Nominations.Get;
using KRAFT.Results.WebApi.Features.Nominations.GetAll;
using KRAFT.Results.WebApi.Features.Nominations.GetAwaitingWeighIn;
using KRAFT.Results.WebApi.Features.Nominations.GetMine;
using KRAFT.Results.WebApi.Features.Nominations.GetRegistered;
using KRAFT.Results.WebApi.Features.Nominations.GetRequestable;
using KRAFT.Results.WebApi.Features.Nominations.GetWaitingRequests;
using KRAFT.Results.WebApi.Features.Nominations.Remove;
using KRAFT.Results.WebApi.Features.Nominations.Request;
using KRAFT.Results.WebApi.Features.Nominations.Withdraw;
using KRAFT.Results.WebApi.Features.Nominations.WithdrawRequest;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal static class NominationEndpoints
{
    internal static IEndpointRouteBuilder MapNominationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/meets/{slug}/nominations")
            .WithTags("Nominations");

        group.MapGetMeetNominationsEndpoint();
        group.MapCreateNominationEndpoint();
        group.MapChangeNominationEndpoint();
        group.MapWithdrawNominationEndpoint();
        group.MapRemoveNominationEndpoint();
        group.MapGetAllMeetNominationsEndpoint();
        group.MapCheckNominationCandidateEndpoint();
        group.MapGetAwaitingWeighInEndpoint();
        group.MapRequestNominationEndpoint();
        group.MapChangeNominationRequestEndpoint();
        group.MapWithdrawNominationRequestEndpoint();
        group.MapApproveNominationRequestEndpoint();
        group.MapDeclineNominationRequestEndpoint();

        endpoints.MapGetMeetRegisteredLiftersEndpoint();
        endpoints.MapGetMyNominationsEndpoint();
        endpoints.MapGetRequestableMeetsEndpoint();
        endpoints.MapGetWaitingNominationRequestsEndpoint();

        return endpoints;
    }
}
