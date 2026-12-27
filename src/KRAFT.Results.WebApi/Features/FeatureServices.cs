using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Dashboard;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Rankings;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.TeamCompetition;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Features.WeightCategories;

namespace KRAFT.Results.WebApi.Features;

internal static class FeatureServices
{
    internal static IServiceCollection AddFeatures(this IServiceCollection services)
    {
        services.AddAthletes();
        services.AddDashboard();
        services.AddEras();
        services.AddMeets();
        services.AddNominations();
        services.AddPlatforms();
        services.AddParticipations();
        services.AddRankings();
        services.AddRecords();
        services.AddUsers();
        services.AddTeamCompetition();
        services.AddClubs();
        services.AddWeightCategories();

        return services;
    }
}
