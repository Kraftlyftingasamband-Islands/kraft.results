using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeGroup;

internal static class ChangeGroupEndpoint
{
    internal const string Name = "ChangeGroup";

    internal static RouteGroupBuilder MapChangeGroupEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/groups/{groupId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int groupId,
            [FromBody] ChangeGroupCommand command,
            [FromServices] ChangeGroupHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, groupId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Moves a group to another platform or session.")
        .WithDescription("The group goes last in the session; without a session id it gets a new one directly after its current one. A session with three groups on the platform answers 409. Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
