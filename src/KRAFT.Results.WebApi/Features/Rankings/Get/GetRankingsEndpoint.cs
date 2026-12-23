using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Rankings.Get;

internal static class GetRankingsEndpoint
{
    internal const string Name = "GetRankings";

    internal static RouteGroupBuilder MapGetRankingsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/", static async Task<Results<Ok<RankingsResponse>, BadRequest<ErrorResponse>>> (
            [FromQuery] string? discipline,
            [FromQuery] string? year,
            [FromQuery] string? equipmentType,
            [FromQuery] string? gender,
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            [FromServices] GetRankingsHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<RankingYear> rankingYear = RankingYear.Parse(year);

            if (rankingYear.IsFailure)
            {
                return TypedResults.BadRequest(new ErrorResponse(rankingYear.Error.Code, rankingYear.Error.Description));
            }

            RankingsResponse result = await handler.Handle(
                RankingDisciplineParser.Parse(discipline),
                rankingYear.FromResult(),
                equipmentType,
                gender,
                page ?? 1,
                pageSize ?? 50,
                cancellationToken);

            return TypedResults.Ok(result);
        })
        .WithName(Name)
        .WithSummary("Gets rankings")
        .WithDescription("Gets a paginated list of rankings filtered by discipline, year ('all', a year, or the season year when left out), equipment type, and gender")
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
