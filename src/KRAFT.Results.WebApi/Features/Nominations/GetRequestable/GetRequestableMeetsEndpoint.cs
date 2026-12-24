using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.GetRequestable;

internal static class GetRequestableMeetsEndpoint
{
    internal const string Name = "GetRequestableMeets";

    internal static IEndpointRouteBuilder MapGetRequestableMeetsEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/users/me/nominations/requestable", static async (
            [FromServices] GetRequestableMeetsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<IReadOnlyList<RequestableMeet>> result = await handler.Handle(cancellationToken);

            return result.Match(
                success: meets => TypedResults.Ok(meets),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithTags("Nominations")
        .WithSummary("Gets the meets open for registration the caller's own athlete may ask to be registered for.")
        .WithDescription("Lists each open meet the athlete has no registration or waiting request for, with the classes to ask for or the reasons the athlete cannot compete; 403 when the caller has no linked athlete.")
        .Produces<IReadOnlyList<RequestableMeet>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization();

        return endpoints;
    }
}
