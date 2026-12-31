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

internal static class MeetEndpoints
{
    internal static IEndpointRouteBuilder MapMeetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/meets")
            .WithTags("Meets");

        group.MapAddParticipantEndpoint();
        group.MapCreateMeetEndpoint();
        group.MapGetMeetTypesEndpoint();
        group.MapGetEarlierMeetsEndpoint();
        group.MapGetMeetOverviewEndpoint();
        group.MapGetMeetsInProgressEndpoint();
        group.MapGetMeetYearsEndpoint();
        group.MapGetMeetsEndpoint();
        group.MapGetMeetDetailsEndpoint();
        group.MapGetMeetManagementEndpoint();
        group.MapGetMeetStreamEndpoint();
        group.MapGetMeetPhotosEndpoint();
        group.MapGetMeetParticipationEndpoint();
        group.MapGetMeetParticipationsEndpoint();
        group.MapGetParticipationWeightCategoryEndpoint();
        group.MapGetMeetTeamPointsEndpoint();
        group.MapUpdateMeetEndpoint();
        group.MapPublishResultsEndpoint();
        group.MapUpdateParticipationEndpoint();
        group.MapRecordAttemptEndpoint();
        group.MapDeleteAttemptEndpoint();
        group.MapSetPlaceEndpoint();
        group.MapRemovePlaceEndpoint();
        group.MapRemoveParticipantEndpoint();
        group.MapDeleteMeetEndpoint();

        return group;
    }
}
