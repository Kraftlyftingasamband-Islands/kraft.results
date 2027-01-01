using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.Correct;

internal static class CorrectBanEndpoint
{
    internal const string Name = "CorrectBan";

    internal static RouteGroupBuilder MapCorrectBanEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/{slug}/bans/{banId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int banId,
            [FromBody] CorrectBanCommand command,
            [FromServices] CorrectBanHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, banId, command, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: BanErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Corrects a competition ban.")
        .WithDescription("Sets the period of a ban and recalculates the results of the meets that start in the old or the new one.")
        .Produces(StatusCodes.Status204NoContent)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
