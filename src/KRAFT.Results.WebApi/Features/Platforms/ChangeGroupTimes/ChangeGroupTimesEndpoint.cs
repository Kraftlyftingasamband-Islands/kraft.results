using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeGroupTimes;

internal static class ChangeGroupTimesEndpoint
{
    internal const string Name = "ChangeGroupTimes";

    internal static RouteGroupBuilder MapChangeGroupTimesEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/groups/{groupId:int}/times", static async (
            [FromRoute] string slug,
            [FromRoute] int groupId,
            [FromBody] ChangeGroupTimesCommand command,
            [FromServices] ChangeGroupTimesHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, groupId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Changes a group's start, weigh-in and equipment check times.")
        .WithDescription("A changed start of the first group of a platform's part of the day moves the part's other times and suggests the empty ones. Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
