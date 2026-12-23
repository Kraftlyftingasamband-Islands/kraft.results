using KRAFT.Results.Contracts.TeamCompetition;

using Microsoft.AspNetCore.Mvc;

namespace KRAFT.Results.WebApi.Features.TeamCompetition.GetYears;

internal static class GetTeamCompetitionYearsEndpoint
{
    internal const string Name = "GetTeamCompetitionYears";

    internal static RouteGroupBuilder MapGetTeamCompetitionYearsEndpoint(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/years", static async (
            [FromServices] GetTeamCompetitionYearsHandler handler,
            CancellationToken cancellationToken) =>
        {
            TeamCompetitionYears response = await handler.Handle(cancellationToken);
            return TypedResults.Ok(response);
        })
        .WithName(Name)
        .WithSummary("Gets the team competition seasons")
        .WithDescription("Gets each team competition season from 2010 that has team points, with its winners when the season is final")
        .Produces<TeamCompetitionYears>()
        .ProducesProblem(StatusCodes.Status500InternalServerError);

        return endpoints;
    }
}
