using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.CreateForClub;

internal static class CreateClubAthleteEndpoint
{
    internal const string Name = "CreateClubAthlete";

    internal static RouteGroupBuilder MapCreateClubAthleteEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{slug}/athletes", static async (
            [FromRoute] string slug,
            [FromBody] CreateClubAthleteCommand command,
            [FromServices] CreateClubAthleteHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<CreateAthleteResponse> result = await handler.Handle(slug, command, cancellationToken);

            return result.Match<IResult>(
                success: created => TypedResults.Created($"/athletes/{created.Slug}", created),
                failure: error => error.Code switch
                {
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    ClubErrors.ClubNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    ClubAdminErrors.ForbiddenCode => TypedResults.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: error.Code,
                        detail: error.Description),
                    AthleteErrors.AlreadyExistsCode
                        or ErrorCodes.AthletesKennitalaInClub
                        or ErrorCodes.AthletesKennitalaInOtherClub
                        or ErrorCodes.KennitalaTaken => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Adds a new lifter to a club.")
        .WithDescription("A club admin adds a lifter to their own club from the joining date they enter; the date is marked as entered by the club.")
        .Produces<CreateAthleteResponse>(StatusCodes.Status201Created)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization();

        return endpoints;
    }
}
