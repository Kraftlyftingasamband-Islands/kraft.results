using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.GetAll;

internal static class GetAllMeetNominationsEndpoint
{
    internal const string Name = "GetAllMeetNominations";

    internal static RouteGroupBuilder MapGetAllMeetNominationsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/all", static async (
            [FromRoute] string slug,
            [FromServices] GetAllMeetNominationsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<AllMeetNominations> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: nominations => TypedResults.Ok(nominations),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets every club's registrations for a meet, with each lifter's kennitala and marks.")
        .WithDescription("Global admins only.")
        .Produces<AllMeetNominations>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
