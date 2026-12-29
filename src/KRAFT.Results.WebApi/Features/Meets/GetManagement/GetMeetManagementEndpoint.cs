using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.GetManagement;

internal static class GetMeetManagementEndpoint
{
    internal const string Name = "GetMeetManagement";

    internal static RouteGroupBuilder MapGetMeetManagementEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/management", static async (
            [FromRoute] string slug,
            [FromServices] GetMeetManagementHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<MeetManagement> result = await handler.Handle(slug, cancellationToken);

            return result.Match<IResult>(
                success: value => TypedResults.Ok(value),
                failure: error => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)));
        })
        .RequireAuthorization()
        .WithName(Name)
        .WithSummary("Gets which of the meet's work pages the meet bar links to for the caller.")
        .WithDescription("Open to any signed-in user; one who may open none of the pages gets every value false and no platforms. A club admin's club is read from the database, and only whether the club has a registration affects the answer.")
        .Produces<MeetManagement>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return endpoints;
    }
}
