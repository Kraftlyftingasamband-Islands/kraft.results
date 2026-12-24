using KRAFT.Results.WebApi.Features.Athletes.Claims.Answer;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetAnswered;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;
using KRAFT.Results.WebApi.Features.Athletes.Claims.Undo;
using KRAFT.Results.WebApi.Features.Athletes.Claims.Withdraw;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

internal static class AthleteClaimEndpoints
{
    internal static IEndpointRouteBuilder MapAthleteClaimEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/claims")
            .WithTags("Athlete claims");

        group.MapGetWaitingAthleteClaimsEndpoint();
        group.MapGetAnsweredAthleteClaimsEndpoint();
        group.MapAnswerAthleteClaimEndpoints();
        group.MapUndoAthleteClaimEndpoint();
        group.MapWithdrawAthleteClaimEndpoint();

        return endpoints;
    }
}
