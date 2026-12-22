using KRAFT.Results.Contracts.Meets;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.GetYears;

internal static class GetMeetYearsEndpoint
{
    internal const string Name = "GetMeetYears";

    internal static RouteGroupBuilder MapGetMeetYearsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/years", static async (
            [FromServices] GetMeetYearsHandler handler,
            CancellationToken cancellationToken) =>
        {
            MeetYears result = await handler.Handle(cancellationToken);

            return result;
        })
        .WithName(Name)
        .WithSummary("Gets the meet count per year")
        .WithDescription("Gets each year that has meets with its meet count, and today's date")
        .Produces<MeetYears>()
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
