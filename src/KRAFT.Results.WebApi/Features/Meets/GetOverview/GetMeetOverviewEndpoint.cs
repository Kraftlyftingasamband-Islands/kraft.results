using KRAFT.Results.Contracts.Meets;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.GetOverview;

internal static class GetMeetOverviewEndpoint
{
    internal const string Name = "GetMeetOverview";

    internal static RouteGroupBuilder MapGetMeetOverviewEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/overview", static async (
            [FromQuery] string? scope,
            [FromServices] GetMeetOverviewHandler handler,
            CancellationToken cancellationToken) =>
        {
            MeetOverview result = await handler.Handle(MeetScopeParser.Parse(scope), cancellationToken);

            return result;
        })
        .WithName(Name)
        .WithSummary("Gets the meets overview")
        .WithDescription("Gets the ongoing and upcoming calendar meets and the latest meets with results")
        .Produces<MeetOverview>()
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
