using KRAFT.Results.WebApi.Features.Rankings.Get;
using KRAFT.Results.WebApi.Features.Rankings.GetMap;

namespace KRAFT.Results.WebApi.Features.Rankings;

internal static class RankingServices
{
    internal static IServiceCollection AddRankings(this IServiceCollection services)
    {
        services.AddScoped<GetRankingsHandler>();
        services.AddScoped<GetRankingMapHandler>();

        return services;
    }
}
