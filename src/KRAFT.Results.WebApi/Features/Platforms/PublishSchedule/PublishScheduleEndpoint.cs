using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.PublishSchedule;

internal static class PublishScheduleEndpoint
{
    internal const string PublishName = "PublishSchedule";
    internal const string UnpublishName = "UnpublishSchedule";

    internal static RouteGroupBuilder MapPublishScheduleEndpoints(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/schedule/publish", static async (
            [FromRoute] string slug,
            [FromServices] PublishScheduleHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Publish(slug, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(PublishName)
        .WithSummary("Publishes the meet's schedule on the meet page (\"Birta dagskrá\").")
        .WithDescription("Answers 409 while registration is open, or while a group with lifters lacks its start, weigh-in start or weigh-in end. Open to an admin, and to a meet operator up to the meet's last day.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        endpoints.MapDelete("/schedule/publish", static async (
            [FromRoute] string slug,
            [FromServices] PublishScheduleHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Unpublish(slug, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(UnpublishName)
        .WithSummary("Hides the meet's schedule again (\"Hætta við birtingu\").")
        .WithDescription("Open to an admin, and to a meet operator up to the meet's last day.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
