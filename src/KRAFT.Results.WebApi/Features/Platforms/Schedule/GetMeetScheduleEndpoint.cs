using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.Schedule;

internal static class GetMeetScheduleEndpoint
{
    internal const string Name = "GetMeetSchedule";

    internal static IEndpointRouteBuilder MapGetMeetScheduleEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/meets/{slug}/schedule", static async (
            [FromRoute] string slug,
            [FromServices] GetMeetScheduleHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<MeetSchedule> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: value => TypedResults.Ok(value),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithTags("Preparation")
        .WithName(Name)
        .WithSummary("Gets the meet page's schedule: each group's times, classes and lifters.")
        .WithDescription("Public once published. Before that only an admin, or a meet operator up to the meet's last day, gets it, with PublishedAt null; others get 404. An international meet answers 409.")
        .Produces<MeetSchedule>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }
}
