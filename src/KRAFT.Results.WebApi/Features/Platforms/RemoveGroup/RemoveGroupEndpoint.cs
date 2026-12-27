using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.RemoveGroup;

internal static class RemoveGroupEndpoint
{
    internal const string Name = "RemoveGroup";

    internal static RouteGroupBuilder MapRemoveGroupEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/groups/{groupId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int groupId,
            [FromServices] RemoveGroupHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, groupId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Removes an empty group.")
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
