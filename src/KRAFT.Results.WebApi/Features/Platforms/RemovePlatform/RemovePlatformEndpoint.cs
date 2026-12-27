using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.RemovePlatform;

internal static class RemovePlatformEndpoint
{
    internal const string Name = "RemovePlatform";

    internal static RouteGroupBuilder MapRemovePlatformEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/platforms/{platformId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int platformId,
            [FromServices] RemovePlatformHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, platformId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Removes a platform without groups.")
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
