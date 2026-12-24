using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.GetState;

internal static class GetAthleteClaimStateEndpoint
{
    internal const string Name = "GetAthleteClaimState";

    internal static RouteGroupBuilder MapGetAthleteClaimStateEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/claim", static async (
            [FromRoute] string slug,
            [FromServices] GetAthleteClaimStateHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<AthleteClaimState> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: state => TypedResults.Ok(state),
                failure: AthleteClaimErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets what the athlete page offers the caller about claiming the athlete.")
        .WithDescription("CanClaim, the caller's own waiting claim, Mine for the caller's own athlete, or NotOffered.")
        .Produces<AthleteClaimState>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization();

        return endpoints;
    }
}
