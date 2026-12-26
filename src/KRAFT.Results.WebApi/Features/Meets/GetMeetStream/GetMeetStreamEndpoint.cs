using System.Net.ServerSentEvents;

using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

internal static class GetMeetStreamEndpoint
{
    internal const string Name = "GetMeetStream";

    internal static RouteGroupBuilder MapGetMeetStreamEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/stream", static async (
            [FromRoute] string slug,
            [FromServices] GetMeetStreamHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<IAsyncEnumerable<SseItem<string>>> result = await handler.Handle(slug, cancellationToken);

            return result.Match<IResult>(
                success: events => TypedResults.ServerSentEvents(events),
                failure: _ => TypedResults.NotFound());
        })
        .WithName(Name)
        .WithSummary("Streams a notice each time an ongoing meet changes, as server-sent events.")
        .WithDescription("Sends 'connected' at once, 'changed' after a committed change to the meet, its participations, attempts or records, and 'heartbeat' when nothing changed for five minutes. Each event carries only the meet slug; results are read through the meet endpoints. Not found when the meet is unknown or not ongoing.")
        .Produces<string>(contentType: "text/event-stream")
        .ProducesProblem(StatusCodes.Status404NotFound);

        return endpoints;
    }
}
