using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins.GetPanel;

internal static class GetClubAdminPanelEndpoint
{
    internal const string Name = "GetClubAdminPanel";

    internal static RouteGroupBuilder MapGetClubAdminPanelEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{slug}/admin-panel", static async (
            [FromRoute] string slug,
            [FromServices] GetClubAdminPanelHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<ClubAdminPanel> result = await handler.Handle(slug, cancellationToken);

            return result.Match<IResult>(
                success: panel => TypedResults.Ok(panel),
                failure: error => error.Code switch
                {
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    ClubErrors.ClubNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    _ => TypedResults.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: error.Code,
                        detail: error.Description),
                });
        })
        .WithName(Name)
        .WithSummary("Gets the club's waiting claims, its admins and the other users linked to its athletes.")
        .WithDescription("Open to global admins and to the club's own admins.")
        .Produces<ClubAdminPanel>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization();

        return endpoints;
    }
}
