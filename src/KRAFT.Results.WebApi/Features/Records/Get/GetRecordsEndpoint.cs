using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Records.Get;

internal static class GetRecordsEndpoint
{
    internal const string Name = "GetRecords";

    internal static RouteGroupBuilder MapGetRecordsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/", static async Task<Results<Ok<List<RecordGroup>>, BadRequest<ErrorResponse>>> (
            [FromQuery] string gender,
            [FromQuery] string ageCategory,
            [FromQuery] string? equipmentType,
            [FromQuery] string? era,
            [FromServices] GetRecordsHandler handler,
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

            List<RecordGroup> result = await handler.Handle(scope.FromResult(), cancellationToken);

            return TypedResults.Ok(result);
        })
        .WithName(Name)
        .WithSummary("Gets records")
        .WithDescription("Gets records filtered by gender, age category, equipment type, and optionally era")
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
