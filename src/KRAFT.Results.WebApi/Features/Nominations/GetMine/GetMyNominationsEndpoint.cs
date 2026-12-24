using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Nominations.GetMine;

internal static class GetMyNominationsEndpoint
{
    internal const string Name = "GetMyNominations";

    internal static IEndpointRouteBuilder MapGetMyNominationsEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/users/me/nominations", static async (
            [FromServices] GetMyNominationsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<IReadOnlyList<MyRegistration>> result = await handler.Handle(cancellationToken);

            return result.Match(
                success: registrations => TypedResults.Ok(registrations),
                failure: NominationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithTags("Nominations")
        .WithSummary("Gets the registrations of the caller's own athlete for meets that have not ended.")
        .WithDescription("The athlete is the one linked to the caller's user; 403 when the caller has none.")
        .Produces<IReadOnlyList<MyRegistration>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization();

        return endpoints;
    }
}
