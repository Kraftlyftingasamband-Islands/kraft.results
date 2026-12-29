using KRAFT.Results.Contracts.Meets;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.GetEarlier;

internal static class GetEarlierMeetsEndpoint
{
    internal const string Name = "GetEarlierMeets";

    internal static RouteGroupBuilder MapGetEarlierMeetsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/earlier", static async (
            [FromServices] GetEarlierMeetsHandler handler,
            CancellationToken cancellationToken) =>
        {
            IReadOnlyList<EarlierMeet> result = await handler.Handle(cancellationToken);

            return TypedResults.Ok(result);
        })
        .WithName(Name)
        .WithSummary("Gets the newest meet of each title")
        .WithDescription("One row per title, newest first, with the settings a new meet can take over. Titles that differ only in case or spaces are the same.")
        .Produces<IReadOnlyList<EarlierMeet>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
