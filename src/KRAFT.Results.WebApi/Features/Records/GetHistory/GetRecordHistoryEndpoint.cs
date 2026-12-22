using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Records.GetHistory;

internal static class GetRecordHistoryEndpoint
{
    internal const string Name = "GetRecordHistory";

    internal static RouteGroupBuilder MapGetRecordHistoryEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{gender}/{ageCategory}/{weightClass}/{lift}/history", static async Task<Results<Ok<RecordHistoryResponse>, BadRequest<ErrorResponse>, NotFound<ErrorResponse>>> (
            [FromRoute] string gender,
            [FromRoute] string ageCategory,
            [FromRoute] string weightClass,
            [FromRoute] string lift,
            [FromQuery] string? equipmentType,
            [FromQuery] string? era,
            [FromServices] GetRecordHistoryHandler handler,
            [FromServices] ResultsDbContext dbContext,
            [FromServices] TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            Result<RecordBoardScope> scope = await RecordBoardScope.ResolveAsync(
                gender,
                ageCategory,
                equipmentType,
                era,
                dbContext,
                timeProvider,
                cancellationToken);

            if (scope.IsFailure)
            {
                return TypedResults.BadRequest(new ErrorResponse(scope.Error.Code, scope.Error.Description));
            }

            Result<RecordHistoryResponse> result = await handler.Handle(scope.FromResult(), weightClass, lift, cancellationToken);

            return result.Match<Results<Ok<RecordHistoryResponse>, BadRequest<ErrorResponse>, NotFound<ErrorResponse>>>(
                response => TypedResults.Ok(response),
                error => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)));
        })
        .WithName(Name)
        .WithSummary("Gets record history")
        .WithDescription("Gets the current record and every record in one slot, addressed by gender, age category, weight class, lift, equipment type and era")
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
