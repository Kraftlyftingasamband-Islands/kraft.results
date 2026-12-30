using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeSession;

internal static class ChangeSessionEndpoint
{
    internal const string Name = "ChangeSession";

    internal static RouteGroupBuilder MapChangeSessionEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/sessions/{sessionId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int sessionId,
            [FromBody] ChangeSessionCommand command,
            [FromServices] ChangeSessionHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, sessionId, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Changes a session's day and weigh-in start.")
        .WithDescription("A null weigh-in start clears the typed one, so the session follows the one before it on the day. Answers 400 for a day outside the meet, and for a weigh-in start out of order with the sessions next to it on the day. Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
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
