using KRAFT.Results.WebApi.Features.Athletes.Claims.Undo;
using KRAFT.Results.WebApi.Features.Clubs.ClubAdmins.Change;
using KRAFT.Results.WebApi.Features.Users.ChangePassword;
using KRAFT.Results.WebApi.Features.Users.ChangeRole;
using KRAFT.Results.WebApi.Features.Users.CheckPasswordResetLink;
using KRAFT.Results.WebApi.Features.Users.Create;
using KRAFT.Results.WebApi.Features.Users.CreatePasswordResetLink;
using KRAFT.Results.WebApi.Features.Users.Delete;
using KRAFT.Results.WebApi.Features.Users.Get;
using KRAFT.Results.WebApi.Features.Users.GetEditDetails;
using KRAFT.Results.WebApi.Features.Users.GetMe;
using KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequests;
using KRAFT.Results.WebApi.Features.Users.GetMyWaitingRequestsStream;
using KRAFT.Results.WebApi.Features.Users.Login;
using KRAFT.Results.WebApi.Features.Users.MarkAnswersSeen;
using KRAFT.Results.WebApi.Features.Users.Register;
using KRAFT.Results.WebApi.Features.Users.RenewToken;
using KRAFT.Results.WebApi.Features.Users.ResetPassword;
using KRAFT.Results.WebApi.Features.Users.Update;

namespace KRAFT.Results.WebApi.Features.Users;

internal static class UserEndpoints
{
    internal static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder group = endpoints.MapGroup("/users")
            .WithTags("Users");

        group.MapLoginEndpoint();
        group.MapRenewTokenEndpoint();
        group.MapCreateUserEndpoint();
        group.MapRegisterUserEndpoint();
        group.MapDeleteUserEndpoint();
        group.MapGetUsersEndpoint();
        group.MapGetUserEditDetailsEndpoint();
        group.MapUpdateUserEndpoint();
        group.MapChangeUserRoleEndpoint();
        group.MapChangePasswordEndpoint();
        group.MapCreatePasswordResetLinkEndpoint();
        group.MapCheckPasswordResetLinkEndpoint();
        group.MapResetPasswordEndpoint();
        group.MapChangeClubAdminEndpoint();
        group.MapGetMeEndpoint();
        group.MapGetMyWaitingRequestsEndpoint();
        group.MapGetMyWaitingRequestsStreamEndpoint();
        group.MapMarkAnswersSeenEndpoint();
        group.MapUndoMyAthleteEndpoint();

        return endpoints;
    }
}
