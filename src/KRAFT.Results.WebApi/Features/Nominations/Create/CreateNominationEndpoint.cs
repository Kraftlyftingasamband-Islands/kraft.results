using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Create;

internal static class CreateNominationEndpoint
{
    internal const string Name = "CreateNomination";

    internal static RouteGroupBuilder MapCreateNominationEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/", static async (
            [FromRoute] string slug,
            [FromBody] CreateNominationCommand command,
            [FromServices] CreateNominationHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<CreatedNomination> result = await handler.Handle(slug, command, cancellationToken);

            return result.Match(
                success: created => TypedResults.Created($"/meets/{slug}/nominations/{created.NominationId}", created),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Registers a lifter for a meet.")
        .WithDescription("Open to global admins and to the admins of the lifter's club on the meet date.")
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
