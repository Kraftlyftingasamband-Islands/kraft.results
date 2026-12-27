using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.DrawLots;

internal static class DrawLotsEndpoint
{
    internal const string Name = "DrawLots";

    internal static RouteGroupBuilder MapDrawLotsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/lots", static async (
            [FromRoute] string slug,
            [FromServices] DrawLotsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Draws a lot number for every lifter of the meet.")
        .WithDescription("Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
