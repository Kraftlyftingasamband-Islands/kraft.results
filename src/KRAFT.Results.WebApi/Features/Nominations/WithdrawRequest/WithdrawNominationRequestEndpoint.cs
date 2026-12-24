using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.WithdrawRequest;

internal static class WithdrawNominationRequestEndpoint
{
    internal const string Name = "WithdrawNominationRequest";

    internal static RouteGroupBuilder MapWithdrawNominationRequestEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapDelete("/requests/{nominationId:int}", static async (
            [FromRoute] string slug,
            [FromRoute] int nominationId,
            [FromServices] WithdrawNominationRequestHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, nominationId, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Withdraws the caller's own request to be registered.")
        .WithDescription("Open to the user who asked, while the request waits and has not lapsed.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
