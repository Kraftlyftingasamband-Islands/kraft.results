using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.ProposeGroups;

internal static class ProposeGroupsEndpoint
{
    internal const string Name = "ProposeGroups";

    internal static RouteGroupBuilder MapProposeGroupsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/groups/proposal", static async (
            [FromRoute] string slug,
            [FromServices] ProposeGroupsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Replaces the meet's groups with the proposed ones.")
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
