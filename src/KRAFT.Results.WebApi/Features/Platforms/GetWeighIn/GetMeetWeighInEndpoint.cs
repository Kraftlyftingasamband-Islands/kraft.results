using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.GetWeighIn;

internal static class GetMeetWeighInEndpoint
{
    internal const string Name = "GetMeetWeighIn";

    internal static RouteGroupBuilder MapGetMeetWeighInEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/weigh-in", static async (
            [FromRoute] string slug,
            [FromServices] GetMeetWeighInHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<MeetWeighIn> result = await handler.Handle(slug, cancellationToken);

            return result.Match(
                success: value => TypedResults.Ok(value),
                failure: PreparationErrorResults.ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Gets each group's lifters with their body weight, openers and rack settings.")
        .WithDescription("Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces<MeetWeighIn>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }
}
