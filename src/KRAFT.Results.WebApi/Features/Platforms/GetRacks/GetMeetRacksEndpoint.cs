using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.GetRacks;

internal static class GetMeetRacksEndpoint
{
    internal const string Name = "GetMeetRacks";

    internal static RouteGroupBuilder MapGetMeetRacksEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/racks", static async (
            [FromRoute] string slug,
            [FromServices] GetMeetRacksHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<MeetRacks> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: value => TypedResults.Ok(value),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets each group's lifters with their rack settings.")
        .WithDescription("Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces<MeetRacks>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
