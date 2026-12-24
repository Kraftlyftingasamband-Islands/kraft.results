using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.GetKennitala;

internal static class GetAthleteKennitalaEndpoint
{
    internal const string Name = "GetAthleteKennitala";

    internal static RouteGroupBuilder MapGetAthleteKennitalaEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/kennitala", static async (
            [FromRoute] string slug,
            [FromServices] GetAthleteKennitalaHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<AthleteKennitala> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: kennitala => TypedResults.Ok(kennitala),
                failure: KennitalaErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets the athlete's kennitala.")
        .WithDescription("The only endpoint that returns a kennitala. Open to global admins, the athlete's user and the admins of the athlete's current club.")
        .Produces<AthleteKennitala>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization();

        return endpoints;
    }
}
