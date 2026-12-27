using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.CorrectLot;

internal static class CorrectLotNumberEndpoint
{
    internal const string Name = "CorrectLotNumber";

    internal static RouteGroupBuilder MapCorrectLotNumberEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/lots/{athleteSlug}", static async (
            [FromRoute] string slug,
            [FromRoute] string athleteSlug,
            [FromBody] CorrectLotNumberCommand command,
            [FromServices] CorrectLotNumberHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, athleteSlug, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Corrects one lifter's lot number.")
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
