using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Platforms;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.GetInProgress;

internal static class GetMeetsInProgressEndpoint
{
    internal const string Name = "GetMeetsInProgress";

    internal static RouteGroupBuilder MapGetMeetsInProgressEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/in-progress", static async (
            [FromServices] GetMeetsInProgressHandler handler,
            CancellationToken cancellationToken) =>
        {
            IReadOnlyList<MeetInProgress> meets = await handler.Handle(cancellationToken);

            return TypedResults.Ok(meets);
        })
        .RequireAuthorization(policy => policy.RequireRole(MeetOperatorAccess.AdminRole, MeetOperatorAccess.MeetOperatorRole))
        .WithName(Name)
        .WithSummary("Gets the meets that need work now, for the front page's \"Mót í vinnslu\".")
        .WithDescription("Open to admins and meet operators. A meet operator gets only the domestic meets held today and those whose registration closed.")
        .Produces<IReadOnlyList<MeetInProgress>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        return endpoints;
    }
}
