using KRAFT.Results.Contracts.Athletes;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.GetOverview;

internal static class GetAthletesOverviewEndpoint
{
    internal const string Name = "GetAthletesOverview";

    internal static RouteGroupBuilder MapGetAthletesOverviewEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/overview", static async (
            [FromServices] GetAthletesOverviewHandler handler,
            CancellationToken cancellationToken) =>
        {
            AthletesOverview result = await handler.Handle(cancellationToken);

            return result;
        })
        .WithName(Name)
        .WithSummary("Gets the athletes overview")
        .WithDescription("Gets the active athletes, sorted by name, with their recent weight classes, and the number of athletes in the register in total and per initial letter")
        .Produces<AthletesOverview>()
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
