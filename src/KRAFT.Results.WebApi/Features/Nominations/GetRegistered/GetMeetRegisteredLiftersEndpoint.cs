using KRAFT.Results.Contracts.Meets;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.GetRegistered;

internal static class GetMeetRegisteredLiftersEndpoint
{
    internal const string Name = "GetMeetRegisteredLifters";

    internal static IEndpointRouteBuilder MapGetMeetRegisteredLiftersEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/meets/{slug}/registered-lifters", static async Task<IResult> (
            [FromRoute] string slug,
            [FromServices] GetMeetRegisteredLiftersHandler handler,
            CancellationToken cancellationToken) =>
            await handler.Handle(slug, cancellationToken) is not { } lifters
                ? TypedResults.NotFound()
                : TypedResults.Ok(lifters))
        .WithTags("Nominations")
        .WithName(Name)
        .WithSummary("Gets the public list of a meet's registered lifters.")
        .WithDescription("While registration is open, empty to everyone but global admins, who get the registrations and participations, one row per lifter. After it closes, the registrations and participations, one row per lifter, until the meet has results.")
        .Produces<IReadOnlyList<MeetRegisteredLifter>>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        return endpoints;
    }
}
