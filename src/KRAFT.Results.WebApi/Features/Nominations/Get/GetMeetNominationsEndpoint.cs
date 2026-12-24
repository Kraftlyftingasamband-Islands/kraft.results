using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.Get;

internal static class GetMeetNominationsEndpoint
{
    internal const string Name = "GetMeetNominations";

    internal static RouteGroupBuilder MapGetMeetNominationsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/", static async (
            [FromRoute] string slug,
            [FromQuery] string? club,
            [FromServices] GetMeetNominationsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<MeetNominations> result = await handler.Handle(slug, club, cancellationToken);

            return result.Match(
                success: nominations => TypedResults.Ok(nominations),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets a club's registrations for a meet and the club's other lifters.")
        .WithDescription("Open to global admins and to the club's own admins. Without a club, the caller's own club.")
        .Produces<MeetNominations>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization();

        return endpoints;
    }
}
