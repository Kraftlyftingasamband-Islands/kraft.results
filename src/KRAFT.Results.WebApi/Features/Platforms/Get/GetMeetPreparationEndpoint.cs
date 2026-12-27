using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.Get;

internal static class GetMeetPreparationEndpoint
{
    internal const string Name = "GetMeetPreparation";

    internal static RouteGroupBuilder MapGetMeetPreparationEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/", static async (
            [FromRoute] string slug,
            [FromServices] GetMeetPreparationHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<MeetPreparation> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: value => TypedResults.Ok(value),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets a meet's lot numbers, platforms and groups.")
        .WithDescription("Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces<MeetPreparation>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
