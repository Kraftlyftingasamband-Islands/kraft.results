using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.WeighIn;

internal static class WeighInEndpoint
{
    internal const string Name = "WeighIn";

    internal static RouteGroupBuilder MapWeighInEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/weigh-in/{athleteSlug}", static async (
            [FromRoute] string slug,
            [FromRoute] string athleteSlug,
            [FromBody] WeighInCommand command,
            [FromServices] WeighInHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, athleteSlug, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Weighs a lifter in with openers.")
        .WithDescription("Saves body weight and one opener per contested lift in one go. A registered lifter without a participation gets one, in the registered class; a weighed lifter's body weight is corrected. An opener left out is cleared. Once lifting has started a saved opener is locked: left out or unchanged it is kept, and another value answers 409 and saves nothing. A new participation gets the registration's rack settings. Unlikely or missing openers answer 409 and save nothing until the request is sent with confirmed. Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization();

        return endpoints;
    }

    private static IResult ToHttpResult(Error error) =>
        error.Code switch
        {
            ErrorCodes.WeighInLiftNotContested
                or ErrorCodes.WeighInOpenerMustBePositive
                or ErrorCodes.WeighInDuplicateOpener
                or MeetErrors.NoMatchingWeightCategoryCode => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
            _ when error.Code.StartsWith("BodyWeight.", StringComparison.Ordinal) => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
            _ => PreparationErrorResults.ToHttpResult(error),
        };
}
