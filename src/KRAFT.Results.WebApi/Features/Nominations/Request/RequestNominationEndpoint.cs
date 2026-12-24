using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Request;

internal static class RequestNominationEndpoint
{
    internal const string Name = "RequestNomination";

    internal static RouteGroupBuilder MapRequestNominationEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/requests", static async (
            [FromRoute] string slug,
            [FromBody] RequestNominationCommand command,
            [FromServices] RequestNominationHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<CreatedNomination> result = await handler.Handle(slug, command, cancellationToken);

            return result.Match(
                success: created => TypedResults.Created($"/meets/{slug}/nominations/requests/{created.NominationId}", created),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Asks the club to register the caller's own athlete for a meet.")
        .WithDescription("Open to a user with a linked athlete while registration is open. The request counts nowhere until the club approves it.")
        .Produces<CreatedNomination>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
