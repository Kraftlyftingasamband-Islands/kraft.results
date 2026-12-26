using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Users.MarkAnswersSeen;

internal static class MarkAnswersSeenEndpoint
{
    internal const string Name = "MarkAnswersSeen";

    internal static RouteGroupBuilder MapMarkAnswersSeenEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPost("/me/answers-seen", static async (
            [FromServices] MarkAnswersSeenHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: _ => TypedResults.Unauthorized());
        })
        .WithName(Name)
        .WithSummary("Marks the caller's answers as an athlete seen.")
        .WithDescription("Answers made until now no longer appear among the Answers of GetMyWaitingRequests, on any device.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .RequireAuthorization();

        return endpoints;
    }
}
