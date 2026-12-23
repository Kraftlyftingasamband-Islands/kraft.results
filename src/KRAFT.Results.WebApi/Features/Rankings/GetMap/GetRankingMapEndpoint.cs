using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Rankings.GetMap;

internal static class GetRankingMapEndpoint
{
    internal const string Name = "GetRankingMap";

    internal static RouteGroupBuilder MapGetRankingMapEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/map", static async Task<Results<Ok<RankingMapResponse>, BadRequest<ErrorResponse>>> (
            [FromQuery] string? discipline,
            [FromQuery] string? year,
            [FromQuery] string? equipmentType,
            [FromQuery] string? gender,
            [FromServices] GetRankingMapHandler handler,
            CancellationToken cancellationToken) =>
        {
            Result<RankingYear> rankingYear = RankingYear.Parse(year);

            if (rankingYear.IsFailure)
            {
                return TypedResults.BadRequest(new ErrorResponse(rankingYear.Error.Code, rankingYear.Error.Description));
            }

            Result<RankingMapResponse> result = await handler.Handle(
                RankingDisciplineParser.Parse(discipline),
                rankingYear.FromResult(),
                equipmentType,
                gender,
                cancellationToken);

            return result.Match<Results<Ok<RankingMapResponse>, BadRequest<ErrorResponse>>>(
                response => TypedResults.Ok(response),
                error => TypedResults.BadRequest(new ErrorResponse(error.Code, error.Description)));
        })
        .WithName(Name)
        .WithSummary("Gets the strength map of a ranking")
        .WithDescription("Gets every ranked lifter with a known body weight, per gender, with lines of equal IPF points. Takes the same filters as the ranking; equipmentType must be 'classic' or 'equipped'. With year 'all' only the top 200 are plotted")
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
