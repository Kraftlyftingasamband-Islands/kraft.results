using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.GetMe;

internal static class GetMeEndpoint
{
    internal const string Name = "GetMe";

    internal static RouteGroupBuilder MapGetMeEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/me", static async (
            [FromServices] GetMeHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<CurrentUser> result = await handler.Handle(cancellationToken);

            return result.Match<IResult>(
                success: me => TypedResults.Ok(me),
                failure: _ => TypedResults.Unauthorized());
        })
        .WithName(Name)
        .WithSummary("Gets the caller's own athlete and the club they administer, each or none.")
        .Produces<CurrentUser>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .RequireAuthorization();

        return endpoints;
    }
}
