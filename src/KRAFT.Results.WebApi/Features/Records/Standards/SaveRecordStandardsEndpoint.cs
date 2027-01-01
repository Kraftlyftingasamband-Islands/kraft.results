using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Users;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Records.Standards;

internal static class SaveRecordStandardsEndpoint
{
    internal const string Name = "SaveRecordStandards";

    internal static RouteGroupBuilder MapSaveRecordStandardsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapPut("/standards", static async (
            [FromBody] SaveRecordStandardsCommand command,
            [FromServices] SaveRecordStandardsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result result = await handler.Handle(command, cancellationToken);

            return result.Match<IResult>(
                success: () => TypedResults.NoContent(),
                failure: error => error.Code switch
                {
                    UserErrors.UserNameClaimMissingCode => TypedResults.Unauthorized(),
                    ErrorCodes.RecordsStandardHasLifter => TypedResults.Conflict(new ErrorResponse(error.Code, error.Description)),
                    _ => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)),
                });
        })
        .WithName(Name)
        .WithSummary("Saves record standards of a board")
        .WithDescription("Sets or removes the standards of the listed slots, all or none of them, then recalculates their records. A weight of null removes the standard.")
        .Produces(StatusCodes.Status204NoContent)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
