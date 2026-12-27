using KRAFT.Results.Contracts.Platforms;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.Running;

internal static class GetRunningPlatformsEndpoint
{
    // Anonymous, so deploy.sh can ask from inside the API container without a login.
    internal static IEndpointRouteBuilder MapGetRunningPlatformsEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/platforms/running", static async (
            [FromServices] GetRunningPlatformsHandler handler,
            CancellationToken cancellationToken) =>
        {
            RunningPlatforms result = await handler.Handle(cancellationToken);
            return TypedResults.Ok(result);
        })
        .WithTags("Platforms")
        .WithName("GetRunningPlatforms")
        .WithSummary("Tells whether any platform is being run right now.")
        .WithDescription("A platform is running while its meet is ongoing today, it had an action within the last two hours and lifts are left on it. Open to anyone; names no meet.")
        .Produces<RunningPlatforms>();

        return endpoints;
    }
}
