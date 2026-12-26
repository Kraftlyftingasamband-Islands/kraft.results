using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.CheckPasswordResetLink;

internal static class CheckPasswordResetLinkEndpoint
{
    internal const string Name = "CheckPasswordResetLink";

    // The token travels in the body because request paths are logged and traced.
    internal static RouteGroupBuilder MapCheckPasswordResetLinkEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/password-reset/check", static async (
            [FromBody] CheckPasswordResetLinkCommand command,
            [FromServices] CheckPasswordResetLinkHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(command, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.Ok(),
                failure: error => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)));
        })
        .WithName(Name)
        .WithSummary("Checks whether a password reset link still works.")
        .WithDescription("Answers 200 for a link that can still be used, and 400 with one code for an unknown, replaced, used or expired link.")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .AllowAnonymous()
        .RequireRateLimiting("login-address");

        return endpoints;
    }
}
