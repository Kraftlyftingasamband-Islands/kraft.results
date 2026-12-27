using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Countries;
using KRAFT.Results.WebApi.Features.Dashboard;
using KRAFT.Results.WebApi.Features.Eras;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.Rankings;
using KRAFT.Results.WebApi.Features.Records;
using KRAFT.Results.WebApi.Features.TeamCompetition;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features;

internal static class FeatureEndpoints
{
    internal static IEndpointRouteBuilder MapFeatureEndpoints(this IEndpointRouteBuilder builder)
    {
        builder.MapAthleteEndpoints();
        builder.MapAthleteClaimEndpoints();
        builder.MapCountryEndpoints();
        builder.MapDashboardEndpoints();
        builder.MapEraEndpoints();
        builder.MapMeetEndpoints();
        builder.MapNominationEndpoints();
        builder.MapPlatformEndpoints();
        builder.MapRankingEndpoints();
        builder.MapRecordEndpoints();
        builder.MapTeamCompetitionEndpoints();
        builder.MapClubEndpoints();
        builder.MapUserEndpoints();

        return builder;
    }
}
