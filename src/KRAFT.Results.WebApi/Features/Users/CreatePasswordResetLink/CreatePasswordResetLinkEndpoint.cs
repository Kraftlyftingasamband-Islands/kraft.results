using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.CreatePasswordResetLink;

internal static class CreatePasswordResetLinkEndpoint
{
    internal const string Name = "CreatePasswordResetLink";

    internal static RouteGroupBuilder MapCreatePasswordResetLinkEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{userId:int}/password-reset-link", static async (
            [FromRoute] int userId,
            [FromServices] CreatePasswordResetLinkHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<CreatedPasswordResetLink> result = await handler.Handle(userId, cancellationToken);

            return result.Match<IResult>(
                success: link => TypedResults.Ok(link),
                failure: error => error.Code switch
                {
                    UserErrors.UserNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Creates a password reset link for a user.")
        .WithDescription("Returns a single-use token that lets the user set a new password within 24 hours. The user's older links stop working.")
        .Produces<CreatedPasswordResetLink>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
