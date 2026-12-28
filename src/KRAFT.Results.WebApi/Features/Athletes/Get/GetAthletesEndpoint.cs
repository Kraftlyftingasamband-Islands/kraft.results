using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.Abstractions;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.Athletes.Get;

internal static class GetAthletesEndpoint
{
    internal const string Name = "GetAthletes";

    internal static RouteGroupBuilder MapGetAthletesEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/", static async Task<Results<Ok<IReadOnlyList<AthleteSummary>>, NotFound<ErrorResponse>>> (
            [FromServices] GetAthletesHandler handler,
            [FromQuery] string? search,
            [FromQuery] DateOnly? meetDate,
            [FromQuery] string? meet,
            [FromQuery] string? letter,
            CancellationToken cancellationToken) =>
        {
            Result<IReadOnlyList<AthleteSummary>> result = await handler.Handle(search, meetDate, meet, letter, cancellationToken);

            return result.Match<Results<Ok<IReadOnlyList<AthleteSummary>>, NotFound<ErrorResponse>>>(
                athletes => TypedResults.Ok(athletes),
                error => TypedResults.NotFound(new ErrorResponse(error.Code, error.Description)));
        })
        .WithName(Name)
        .WithSummary("Gets athletes")
        .WithDescription("Gets a list of all athletes, optionally only those whose name starts with a letter, each marked active or not. With a meet (slug), the club and the eligible age categories are those for the meet's start date and age groups; otherwise meetDate gives the date and every age group counts")
        .Produces<IReadOnlyList<AthleteSummary>>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
