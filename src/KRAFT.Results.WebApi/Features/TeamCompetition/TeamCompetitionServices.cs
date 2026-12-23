using KRAFT.Results.WebApi.Features.TeamCompetition.Get;
using KRAFT.Results.WebApi.Features.TeamCompetition.GetYears;

namespace KRAFT.Results.WebApi.Features.TeamCompetition;

internal static class TeamCompetitionServices
{
    internal static IServiceCollection AddTeamCompetition(this IServiceCollection services)
    {
        services.AddScoped<GetTeamCompetitionHandler>();
        services.AddScoped<GetTeamCompetitionYearsHandler>();

        return services;
    }
}
