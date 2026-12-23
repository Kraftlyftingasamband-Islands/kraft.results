using KRAFT.Results.WebApi.Features.TeamCompetition.Get;
using KRAFT.Results.WebApi.Features.TeamCompetition.GetYears;

namespace KRAFT.Results.WebApi.Features.TeamCompetition;

internal static class TeamCompetitionEndpoints
{
    internal static IEndpointRouteBuilder MapTeamCompetitionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/team-competition")
            .WithTags("TeamCompetition");

        group.MapGetTeamCompetitionEndpoint();
        group.MapGetTeamCompetitionYearsEndpoint();

        return group;
    }
}
