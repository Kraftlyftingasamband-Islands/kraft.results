using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.AddPlatform;

internal static class AddPlatformEndpoint
{
    internal const string Name = "AddPlatform";

    internal static RouteGroupBuilder MapAddPlatformEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/platforms", static async (
            [FromRoute] string slug,
            [FromServices] AddPlatformHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<int> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: platformId => TypedResults.Created($"/meets/{slug}/preparation/platforms/{platformId}", platformId),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Adds a platform to the meet.")
        .WithDescription("Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces<int>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
