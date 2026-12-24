using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims.Request;

internal static class RequestAthleteClaimEndpoint
{
    internal const string Name = "RequestAthleteClaim";

    internal static RouteGroupBuilder MapRequestAthleteClaimEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{slug}/claims", static async (
            [FromRoute] string slug,
            [FromServices] RequestAthleteClaimHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<AthleteClaimState> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: state => TypedResults.Ok(state),
                failure: AthleteClaimErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Claims that the athlete is the caller.")
        .WithDescription("Starts a waiting claim. Refused when the athlete belongs to a user or the caller already has an athlete or a waiting claim.")
        .Produces<AthleteClaimState>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
