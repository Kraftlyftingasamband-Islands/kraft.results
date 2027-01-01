using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Bans.Remove;

internal static class RemoveBanEndpoint
{
    internal const string Name = "RemoveBan";

    internal static RouteGroupBuilder MapRemoveBanEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/{slug}/bans/{banId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int banId,
            [FromServices] RemoveBanHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, banId, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: BanErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Removes a competition ban.")
        .WithDescription("Removes a ban and recalculates the results of the meets that started in its period.")
        .Produces(StatusCodes.Status204NoContent)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
