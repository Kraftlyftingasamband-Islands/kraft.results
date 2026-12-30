using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Platforms.ChangeRackSetting;

internal static class ChangeRackSettingEndpoint
{
    internal const string Name = "ChangeRackSetting";

    internal static RouteGroupBuilder MapChangeRackSettingEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/racks/{athleteSlug}", static async (
            [FromRoute] string slug,
            [FromRoute] string athleteSlug,
            [FromBody] ChangeRackSettingCommand command,
            [FromServices] ChangeRackSettingHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(slug, athleteSlug, command, cancellationToken);

            return result.Match(
                success: () => TypedResults.NoContent(),
                failure: ToHttpResult);
        })
        .WithName(Name)
        .WithSummary("Changes one of a lifter's rack settings.")
        .WithDescription("Changes only the setting the request names, on the lifter's registration and participation; null clears it. Open to an admin, and to a meet operator up to the meet's last day. An international meet answers 409.")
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
                or ErrorCodes.WeighInRackSettingOutOfRange
                or ErrorCodes.WeighInRackPositionUnknown
                or ErrorCodes.WeighInRackSettingUnknown
                or ErrorCodes.WeighInNoteTooLong => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
            _ => PreparationErrorResults.ToHttpResult(error),
        };
}
