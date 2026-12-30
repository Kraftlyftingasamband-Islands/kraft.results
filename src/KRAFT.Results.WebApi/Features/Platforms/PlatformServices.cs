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

internal static class PlatformServices
{
    internal static IServiceCollection AddPlatforms(this IServiceCollection services)
    {
        services.AddScoped<GetMeetPreparationHandler>();
        services.AddScoped<DrawLotsHandler>();
        services.AddScoped<CorrectLotNumberHandler>();
        services.AddScoped<ProposeGroupsHandler>();
        services.AddScoped<MoveLiftersHandler>();
        services.AddScoped<AddGroupHandler>();
        services.AddScoped<ChangeGroupHandler>();
        services.AddScoped<RemoveGroupHandler>();
        services.AddScoped<AddPlatformHandler>();
        services.AddScoped<RemovePlatformHandler>();
        services.AddScoped<ChangeSessionHandler>();
        services.AddScoped<PublishScheduleHandler>();
        services.AddScoped<GetMeetScheduleHandler>();
        services.AddScoped<GetMeetWeighInHandler>();
        services.AddScoped<WeighInHandler>();
        services.AddScoped<GetMeetRacksHandler>();
        services.AddScoped<ChangeRackSettingHandler>();
        services.AddScoped<LivePlatforms>();
        services.AddScoped<LivePlatformCommands>();
        services.AddScoped<RecordAttemptCheck>();
        services.AddScoped<ProjectedPlace>();
        services.AddScoped<GetPlatformStateHandler>();
        services.AddScoped<GetPlatformStreamHandler>();
        services.AddScoped<GetRunningPlatformsHandler>();
        services.AddScoped<PlatformDisplays>();
        services.AddScoped<MeetDisplays>();
        services.AddScoped<GetDisplayStreamHandler>();
        services.AddSingleton<PlatformChangeSignal>();
        services.AddScoped<PlatformChangeInterceptor>();

        return services;
    }
}
