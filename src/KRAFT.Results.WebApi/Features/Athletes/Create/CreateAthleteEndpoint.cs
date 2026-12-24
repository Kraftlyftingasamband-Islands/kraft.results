using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Create;

internal static class CreateAthleteEndpoint
{
    internal const string Name = "CreateAthlete";

    internal static RouteGroupBuilder MapCreateAthleteEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/", static async (
            [FromBody] CreateAthleteCommand command,
            [FromServices] CreateAthleteHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<CreateAthleteResponse> result = await handler.Handle(command, cancellationToken);

            return result.Match<IResult>(
                success: created => TypedResults.Created($"/{created.AthleteId}", created),
                failure: error => error.Code switch
                {
                    AthleteErrors.AlreadyExistsCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Creates a new athlete.")
        .WithDescription("Adds a new athlete to the database and returns its Id and slug.")
        .Produces<CreateAthleteResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
