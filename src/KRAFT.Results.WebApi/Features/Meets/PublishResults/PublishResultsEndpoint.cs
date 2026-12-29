using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Meets.PublishResults;

internal static class PublishResultsEndpoint
{
    internal const string Name = "PublishResults";

    internal static RouteGroupBuilder MapPublishResultsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/{slug}/results/publish", static async (
            [FromRoute] string slug,
            [FromServices] PublishResultsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: error => error.Code switch
                {
                    MeetErrors.MeetNotFoundCode => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)),
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Publishes the meet's results (\"Birta úrslit\").")
        .WithDescription("Sets only the meet's results switch. A meet whose results are already published is left unchanged.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
