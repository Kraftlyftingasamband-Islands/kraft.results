using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Records.Standards;

internal static class GetRecordStandardsEndpoint
{
    internal const string Name = "GetRecordStandards";

    internal static RouteGroupBuilder MapGetRecordStandardsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/standards", static async Task<Results<Ok<List<RecordStandard>>, BadRequest<ErrorResponse>>> (
            [FromQuery] string gender,
            [FromQuery] string ageCategory,
            [FromQuery] string? equipmentType,
            [FromQuery] string? era,
            [FromServices] GetRecordStandardsHandler handler,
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

            return TypedResults.Ok(await handler.Handle(scope.FromResult(), cancellationToken));
        })
        .WithName(Name)
        .WithSummary("Gets the record standards of a board")
        .WithDescription("Gets one item per weight class and lift of the board, with the standard's weight or null, and the lifter when the standard credits one.")
        .ProducesProblem(StatusCodes.Status500InternalServerError)
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
