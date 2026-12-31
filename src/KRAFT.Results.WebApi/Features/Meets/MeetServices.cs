using KRAFT.Results.WebApi.Features.Meets.AddParticipant;
using KRAFT.Results.WebApi.Features.Meets.Create;
using KRAFT.Results.WebApi.Features.Meets.Delete;
using KRAFT.Results.WebApi.Features.Meets.DeleteAttempt;
using KRAFT.Results.WebApi.Features.Meets.Get;
using KRAFT.Results.WebApi.Features.Meets.GetDetails;
using KRAFT.Results.WebApi.Features.Meets.GetEarlier;
using KRAFT.Results.WebApi.Features.Meets.GetInProgress;
using KRAFT.Results.WebApi.Features.Meets.GetManagement;
using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;
using KRAFT.Results.WebApi.Features.Meets.GetMeetTypes;
using KRAFT.Results.WebApi.Features.Meets.GetOverview;
using KRAFT.Results.WebApi.Features.Meets.GetParticipation;
using KRAFT.Results.WebApi.Features.Meets.GetParticipations;
using KRAFT.Results.WebApi.Features.Meets.GetParticipationWeightCategory;
using KRAFT.Results.WebApi.Features.Meets.GetPhotos;
using KRAFT.Results.WebApi.Features.Meets.GetTeamPoints;
using KRAFT.Results.WebApi.Features.Meets.GetYears;
using KRAFT.Results.WebApi.Features.Meets.PublishResults;
using KRAFT.Results.WebApi.Features.Meets.RecordAttempt;
using KRAFT.Results.WebApi.Features.Meets.RemoveParticipant;
using KRAFT.Results.WebApi.Features.Meets.RemovePlace;
using KRAFT.Results.WebApi.Features.Meets.SetPlace;
using KRAFT.Results.WebApi.Features.Meets.Update;
using KRAFT.Results.WebApi.Features.Meets.UpdateParticipation;

namespace KRAFT.Results.WebApi.Features.Meets;

internal static class MeetServices
{
    internal static IServiceCollection AddMeets(this IServiceCollection services)
    {
        services.AddScoped<AddParticipantHandler>();
        services.AddScoped<CreateMeetHandler>();
        services.AddScoped<DeleteAttemptHandler>();
        services.AddScoped<DeleteMeetHandler>();
        services.AddScoped<GetEarlierMeetsHandler>();
        services.AddScoped<GetMeetDetailsHandler>();
        services.AddScoped<GetMeetManagementHandler>();
        services.AddScoped<GetMeetsInProgressHandler>();
        services.AddSingleton<MeetChangeSignal>();
        services.AddScoped<MeetChangeInterceptor>();
        services.AddScoped<GetMeetStreamHandler>();
        services.AddScoped<GetMeetPhotosHandler>();
        services.AddScoped<GetMeetParticipationHandler>();
        services.AddScoped<GetMeetParticipationsHandler>();
        services.AddScoped<GetParticipationWeightCategoryHandler>();
        services.AddScoped<GetMeetsHandler>();
        services.AddScoped<GetMeetOverviewHandler>();
        services.AddScoped<GetMeetTeamPointsHandler>();
        services.AddScoped<GetMeetTypesHandler>();
        services.AddScoped<GetMeetYearsHandler>();
        services.AddScoped<RecordAttemptHandler>();
        services.AddScoped<ParticipationDetailsRules>();
        services.AddScoped<ParticipantAdmission>();
        services.AddScoped<PublishResultsHandler>();
        services.AddScoped<RemoveParticipantHandler>();
        services.AddScoped<RemovePlaceHandler>();
        services.AddScoped<SetPlaceHandler>();
        services.AddScoped<UpdateMeetHandler>();
        services.AddScoped<UpdateParticipationHandler>();

        return services;
    }
}
