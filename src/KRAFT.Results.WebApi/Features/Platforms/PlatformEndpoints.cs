using KRAFT.Results.WebApi.Features.Platforms.AddGroup;
using KRAFT.Results.WebApi.Features.Platforms.AddPlatform;
using KRAFT.Results.WebApi.Features.Platforms.ChangeGroup;
using KRAFT.Results.WebApi.Features.Platforms.ChangeRackSetting;
using KRAFT.Results.WebApi.Features.Platforms.ChangeSession;
using KRAFT.Results.WebApi.Features.Platforms.CorrectLot;
using KRAFT.Results.WebApi.Features.Platforms.Displays;
using KRAFT.Results.WebApi.Features.Platforms.DrawLots;
using KRAFT.Results.WebApi.Features.Platforms.Get;
using KRAFT.Results.WebApi.Features.Platforms.GetRacks;
using KRAFT.Results.WebApi.Features.Platforms.GetWeighIn;
using KRAFT.Results.WebApi.Features.Platforms.Live;
using KRAFT.Results.WebApi.Features.Platforms.MoveLifters;
using KRAFT.Results.WebApi.Features.Platforms.ProposeGroups;
using KRAFT.Results.WebApi.Features.Platforms.PublishSchedule;
using KRAFT.Results.WebApi.Features.Platforms.RemoveGroup;
using KRAFT.Results.WebApi.Features.Platforms.RemovePlatform;
using KRAFT.Results.WebApi.Features.Platforms.Running;
using KRAFT.Results.WebApi.Features.Platforms.Schedule;
using KRAFT.Results.WebApi.Features.Platforms.WeighIn;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal static class PlatformEndpoints
{
    internal static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/meets/{slug}/preparation")
            .WithTags("Preparation");

        group.MapGetMeetPreparationEndpoint();
        group.MapDrawLotsEndpoint();
        group.MapCorrectLotNumberEndpoint();
        group.MapProposeGroupsEndpoint();
        group.MapMoveLiftersEndpoint();
        group.MapAddGroupEndpoint();
        group.MapChangeGroupEndpoint();
        group.MapRemoveGroupEndpoint();
        group.MapAddPlatformEndpoint();
        group.MapRemovePlatformEndpoint();
        group.MapChangeSessionEndpoint();
        group.MapPublishScheduleEndpoints();
        group.MapGetMeetWeighInEndpoint();
        group.MapWeighInEndpoint();
        group.MapGetMeetRacksEndpoint();
        group.MapChangeRackSettingEndpoint();

        endpoints.MapGetMeetScheduleEndpoint();
        endpoints.MapLivePlatformEndpoints();
        endpoints.MapGetRunningPlatformsEndpoint();
        endpoints.MapDisplayEndpoints();

        return endpoints;
    }
}
