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
using KRAFT.Results.WebApi.Features.Users.Infrastructure;
using KRAFT.Results.WebApi.Features.Users.Login;
using KRAFT.Results.WebApi.Features.Users.MarkAnswersSeen;
using KRAFT.Results.WebApi.Features.Users.Register;
using KRAFT.Results.WebApi.Features.Users.RenewToken;
using KRAFT.Results.WebApi.Features.Users.ResetPassword;
using KRAFT.Results.WebApi.Features.Users.Update;

namespace KRAFT.Results.WebApi.Features.Users;

internal static class UserServices
{
    internal static IServiceCollection AddUsers(this IServiceCollection services)
    {
        services.AddScoped<LoginHandler>();
        services.AddScoped<RenewTokenHandler>();
        services.AddScoped<TokenProvider>();
        services.AddScoped<CreateUserHandler>();
        services.AddScoped<RegisterUserHandler>();
        services.AddScoped<DeleteUserHandler>();
        services.AddScoped<GetUsersHandler>();
        services.AddScoped<GetUserEditDetailsHandler>();
        services.AddScoped<UpdateUserHandler>();
        services.AddScoped<ChangeUserRoleHandler>();
        services.AddScoped<ChangePasswordHandler>();
        services.AddScoped<CreatePasswordResetLinkHandler>();
        services.AddScoped<CheckPasswordResetLinkHandler>();
        services.AddScoped<ResetPasswordHandler>();
        services.AddScoped<GetMeHandler>();
        services.AddScoped<GetMyWaitingRequestsHandler>();
        services.AddScoped<MarkAnswersSeenHandler>();
        services.AddSingleton<WaitingRequestsSignal>();
        services.AddScoped<GetMyWaitingRequestsStreamHandler>();
        services.AddScoped<WaitingRequestsChangeInterceptor>();

        services.AddOptions<JwtOptions>()
            .Configure<IConfiguration>((options, configuration)
                => configuration.GetRequiredSection(JwtOptions.SectionName).Bind(options))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }
}
