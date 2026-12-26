using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.ResetPassword;

internal static class ResetPasswordEndpoint
{
    internal const string Name = "ResetPassword";

    // The token travels in the body because request paths are logged and traced.
    internal static RouteGroupBuilder MapResetPasswordEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/password-reset", static async (
            [FromBody] ResetPasswordCommand command,
            [FromServices] ResetPasswordHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(command, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.Ok(),
                failure: error => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)));
        })
        .WithName(Name)
        .WithSummary("Sets a new password through a password reset link.")
        .WithDescription("Sets the password of the link's user and uses up the link. Answers 400 for mismatched or too short passwords, and for a link that no longer works.")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .AllowAnonymous()
        .RequireRateLimiting("login-address");

        return endpoints;
    }
}
