using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.Add;

internal static class AddBanEndpoint
{
    internal const string Name = "AddBan";

    internal static RouteGroupBuilder MapAddBanEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{slug}/bans", static async (
            [FromRoute] string slug,
            [FromBody] AddBanCommand command,
            [FromServices] AddBanHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<int> result = await handler.Handle(slug, command, cancellationToken);

            return result.Match<IResult>(
                success: id => TypedResults.Created($"/athletes/{slug}/bans/{id}", new { BanId = id }),
                failure: BanErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Adds a competition ban.")
        .WithDescription("Bans an athlete for a period and recalculates the results of the meets that start in it.")
        .Produces(StatusCodes.Status201Created)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
