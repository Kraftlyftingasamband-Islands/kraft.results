using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.AddGroup;

internal static class AddGroupEndpoint
{
    internal const string Name = "AddGroup";

    internal static RouteGroupBuilder MapAddGroupEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/groups", static async (
            [FromRoute] string slug,
            [FromBody] AddGroupCommand command,
            [FromServices] AddGroupHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<int> result = await handler.Handle(slug, command, cancellationToken);

            return result.Match(
                success: groupId => TypedResults.Created($"/meets/{slug}/preparation/groups/{groupId}", groupId),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Adds an empty group to a platform.")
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
