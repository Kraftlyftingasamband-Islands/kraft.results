using KRAFT.Results.Contracts.TeamCompetition;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.TeamCompetition.Get;

internal static class GetTeamCompetitionEndpoint
{
    internal const string Name = "GetTeamCompetition";
    internal const string LatestName = "GetLatestTeamCompetition";

    internal static RouteGroupBuilder MapGetTeamCompetitionEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/{year:int}", static async (
            [FromRoute] int year,
            [FromServices] GetTeamCompetitionHandler handler,
            CancellationToken cancellationToken) =>
        {
            TeamCompetitionResponse response = await handler.Handle(year, cancellationToken);
            return TypedResults.Ok(response);
        })
        .WithName(Name)
        .WithSummary("Gets team competition standings")
        .WithDescription("Gets team competition standings for the specified year")
        .Produces<TeamCompetitionResponse>()
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        endpoints.MapGet("/", static async (
            [FromServices] GetTeamCompetitionHandler handler,
            CancellationToken cancellationToken) =>
        {
            TeamCompetitionResponse response = await handler.HandleLatest(cancellationToken);
            return TypedResults.Ok(response);
        })
        .WithName(LatestName)
        .WithSummary("Gets the latest team competition standings")
        .WithDescription("Gets team competition standings for the latest year with team points, or the current year when no year has any")
        .Produces<TeamCompetitionResponse>()
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
