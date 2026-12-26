using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.Register;

internal static class RegisterUserEndpoint
{
    internal const string Name = "RegisterUser";

    internal static RouteGroupBuilder MapRegisterUserEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/register", static async (
            [FromBody] RegisterUserCommand command,
            [FromServices] RegisterUserHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<AuthenticatedResponse> result = await handler.Handle(command, cancellationToken);

            return result.Match<IResult>(
                success: response => TypedResults.Ok(response),
                failure: error => error.Code switch
                {
                    UserErrors.UserNameExistsCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    UserErrors.EmailExistsCode => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Registers a new account and signs it in.")
        .WithDescription("Creates a self-registered user without any role and returns a JWT token for it.")
        .Produces<AuthenticatedResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status429TooManyRequests)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .AllowAnonymous()
        .RequireRateLimiting("register");

        return endpoints;
    }
}
