using System.Net.ServerSentEvents;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal static class LivePlatformEndpoints
{
    private const string Access = "Open to an admin, and to a meet operator, on the days the meet is ongoing; on other days it answers 409.";

    internal static IEndpointRouteBuilder MapLivePlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/meets/{slug}/platforms/{number:int}")
            .WithTags("Platforms")
            .RequireAuthorization();

        group.MapGet("/", static async (
            [FromRoute] string slug,
            [FromRoute] int number,
            [FromServices] GetPlatformStateHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<PlatformState> result = await handler.Handle(slug, number, cancellationToken);
            return result.Match(success: value => TypedResults.Ok(value), failure: ToHttpResult);
        })
        .WithName("GetPlatformState")
        .WithSummary("Gets a running platform's state: current lifter, order, clock, next weights and the group's table.")
        .WithDescription(Access)
        .Produces<PlatformState>()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/stream", static async (
            [FromRoute] string slug,
            [FromRoute] int number,
            [FromServices] GetPlatformStreamHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<IAsyncEnumerable<SseItem<string>>> result = await handler.Handle(slug, number, cancellationToken);
            return result.Match<IResult>(success: events => TypedResults.ServerSentEvents(events), failure: ToHttpResult);
        })
        .WithName("GetPlatformStream")
        .WithSummary("Streams a running platform's whole state as server-sent events.")
        .WithDescription("Sends 'state' with the platform's state as JSON on connecting and after every committed change of the meet, with no merge window, and 'heartbeat' when nothing changed for ten seconds. " + Access)
        .Produces<string>(contentType: "text/event-stream")
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        MapCommand<LiftCommand>(group, "/bar-ready", "BarReady", "\"Stöng tilbúin\": starts the lifter's minute and holds the current lifter until the lift is marked.", static (c, s, n, cmd, ct) => c.BarReadyAsync(s, n, cmd, ct));
        MapCommand<LiftCommand>(group, "/lift-started", "LiftStarted", "\"Lyfta hafin\": stops the lifter's minute.", static (c, s, n, cmd, ct) => c.StartLiftAsync(s, n, cmd, ct));
        MapCommand<MarkLiftCommand>(group, "/marks", "MarkLift", "Marks the current lift good or failed and records it as an attempt.", static (c, s, n, cmd, ct) => c.MarkAsync(s, n, cmd, ct));
        MapCommand<RequestWeightCommand>(group, "/requested-weights", "RequestWeight", "Saves a lifter's weight for a round not yet marked.", static (c, s, n, cmd, ct) => c.RequestWeightAsync(s, n, cmd, ct));

        return endpoints;
    }

    private static void MapCommand<TCommand>(
        RouteGroupBuilder group,
        string pattern,
        string name,
        string summary,
        Func<LivePlatformCommands, string, int, TCommand, CancellationToken, Task<Result>> run)
    {
        group.MapPost(pattern, async (
            [FromRoute] string slug,
            [FromRoute] int number,
            [FromBody] TCommand command,
            [FromServices] LivePlatformCommands commands,
            CancellationToken cancellationToken) =>
        {
            Result result = await run(commands, slug, number, command, cancellationToken);
            return result.Match(success: () => TypedResults.NoContent(), failure: ToHttpResult);
        })
        .WithName(name)
        .WithSummary(summary)
        .WithDescription("The request names the lifter, lift and round it is for; when that is not the current one it answers 409 and saves nothing, as it does when another action on the platform was saved at the same time. " + Access)
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);
    }

    // An attempt out of order answers as on the results page.
    private static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            ErrorCodes.MeetsAttemptOutOfOrder
                or ErrorCodes.PlatformsWeightMustBePositive
                or ErrorCodes.PlatformsLiftNotContested
                or ErrorCodes.PlatformsRoundUnknown => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
            _ => PreparationErrorResults.ToHttpResult(error),
        };
}
