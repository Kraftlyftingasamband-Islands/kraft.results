using System.Security.Claims;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.RenewToken;

internal static class RenewTokenEndpoint
{
    internal const string Name = "RenewToken";

    internal static RouteGroupBuilder MapRenewTokenEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/renew", static async (
            ClaimsPrincipal caller,
            [FromServices] RenewTokenHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<AuthenticatedResponse> result = await handler.Handle(caller, cancellationToken);

            return result.Match<IResult>(
                success: response => TypedResults.Ok(response),
                failure: _ => TypedResults.Unauthorized());
        })
        .WithName(Name)
        .WithSummary("Replaces the caller's token with a new one.")
        .WithDescription("Returns a new token with the same login time and the roles in the database. Refused 12 hours after the login, after a password change, or when the user no longer exists.")
        .Produces<AuthenticatedResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .RequireAuthorization();

        return endpoints;
    }
}
