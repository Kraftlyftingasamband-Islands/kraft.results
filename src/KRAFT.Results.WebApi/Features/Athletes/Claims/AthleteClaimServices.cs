using KRAFT.Results.WebApi.Features.Athletes.Claims.Answer;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetAnswered;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetState;
using KRAFT.Results.WebApi.Features.Athletes.Claims.GetWaiting;
using KRAFT.Results.WebApi.Features.Athletes.Claims.Request;
using KRAFT.Results.WebApi.Features.Athletes.Claims.Undo;
using KRAFT.Results.WebApi.Features.Athletes.Claims.Withdraw;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

internal static class AthleteClaimServices
{
    internal static IServiceCollection AddAthleteClaims(this IServiceCollection services)
    {
        services.AddScoped<GetAthleteClaimStateHandler>();
        services.AddScoped<RequestAthleteClaimHandler>();
        services.AddScoped<WithdrawAthleteClaimHandler>();
        services.AddScoped<ApproveAthleteClaimHandler>();
        services.AddScoped<RejectAthleteClaimHandler>();
        services.AddScoped<UndoAthleteClaimHandler>();
        services.AddScoped<GetWaitingAthleteClaimsHandler>();
        services.AddScoped<GetAnsweredAthleteClaimsHandler>();

        return services;
    }
}
