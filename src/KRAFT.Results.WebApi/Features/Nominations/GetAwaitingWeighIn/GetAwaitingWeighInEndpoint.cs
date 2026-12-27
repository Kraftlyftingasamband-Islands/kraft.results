using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.GetAwaitingWeighIn;

internal static class GetAwaitingWeighInEndpoint
{
    internal const string Name = "GetAwaitingWeighIn";

    internal static RouteGroupBuilder MapGetAwaitingWeighInEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/awaiting-weigh-in", static async (
            [FromRoute] string slug,
            [FromServices] GetAwaitingWeighInHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<List<AwaitingWeighInLifter>> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: lifters => TypedResults.Ok(lifters),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets the registered lifters of a meet who have no participation yet.")
        .WithDescription("For the results entry page, sorted by name in Icelandic order. Open to an admin, and to a meet operator up to the meet's last day.")
        .Produces<List<AwaitingWeighInLifter>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization();

        return endpoints;
    }
}
