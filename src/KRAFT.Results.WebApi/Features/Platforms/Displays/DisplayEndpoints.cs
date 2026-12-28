using System.Net.ServerSentEvents;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Platforms.Live;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.Displays;

internal static class DisplayEndpoints
{
    private const string KeyAccess = "Open to anyone holding the platform's display key, until the meet's last day has passed. An unknown or replaced key, or a meet past its last day, answers 404 Displays.NotFound.";
    private const string OperatorAccess = "Open to an admin, and to a meet operator up to the meet's last day, on a domestic meet.";

    internal static IEndpointRouteBuilder MapDisplayEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder displays = endpoints.MapGroup("/displays/{key}")
            .WithTags("Displays")
            .AllowAnonymous();

        displays.MapGet("/", static async (
            [FromRoute] string key,
            [FromServices] PlatformDisplays handler,
            CancellationToken cancellationToken) =>
        {
            Result<LivePlatformKey> found = await handler.FindAsync(key, cancellationToken);

            if (found.IsFailure)
            {
                return NotFound(found.Error);
            }

            return TypedResults.Ok(await handler.ReadAsync(found.FromResult(), cancellationToken));
        })
        .WithName("GetDisplayState")
        .WithSummary("Gets what a platform's displays at the venue show: the current lifter, the next one and the last mark.")
        .WithDescription(KeyAccess)
        .Produces<DisplayState>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        displays.MapGet("/stream", static async (
            [FromRoute] string key,
            [FromServices] GetDisplayStreamHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<IAsyncEnumerable<SseItem<string>>> result = await handler.Handle(key, cancellationToken);
            return result.Match<IResult>(success: events => TypedResults.ServerSentEvents(events), failure: NotFound);
        })
        .WithName("GetDisplayStream")
        .WithSummary("Streams a platform's display state as server-sent events.")
        .WithDescription("Sends 'state' with the display state as JSON on connecting and after every committed change of the meet, with no merge window, and 'heartbeat' when nothing changed for ten seconds. Ends when the key is replaced or the meet's last day has passed. " + KeyAccess)
        .Produces<string>(contentType: "text/event-stream")
        .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet("/meets/{slug}/displays", static async (
            [FromRoute] string slug,
            [FromServices] MeetDisplays handler,
            CancellationToken cancellationToken) =>
        {
            Result<IReadOnlyList<MeetDisplayLink>> result = await handler.GetAsync(slug, cancellationToken);
            return result.Match(success: value => TypedResults.Ok(value), failure: PreparationErrorResults.ToHttpResult);
        })
        .RequireAuthorization()
        .WithTags("Displays")
        .WithName("GetMeetDisplays")
        .WithSummary("Gets the display key of each platform with a group, for the \"Skjáir\" card.")
        .WithDescription("Empty once the meet's last day has passed. " + OperatorAccess)
        .Produces<IReadOnlyList<MeetDisplayLink>>()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost("/meets/{slug}/platforms/{number:int}/display-key/renewal", static async (
            [FromRoute] string slug,
            [FromRoute] int number,
            [FromServices] MeetDisplays handler,
            CancellationToken cancellationToken) =>
        {
            Result<MeetDisplayLink> result = await handler.RenewAsync(slug, number, cancellationToken);
            return result.Match(success: value => TypedResults.Ok(value), failure: PreparationErrorResults.ToHttpResult);
        })
        .RequireAuthorization()
        .WithTags("Displays")
        .WithName("RenewDisplayKey")
        .WithSummary("\"Endurnýja tengla\": replaces a platform's display key; screens open with the old key stop showing the meet.")
        .WithDescription(OperatorAccess)
        .Produces<MeetDisplayLink>()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static IResult NotFound(Error error) => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description));
}
