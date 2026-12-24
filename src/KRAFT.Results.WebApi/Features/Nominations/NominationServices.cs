using KRAFT.Results.WebApi.Features.Nominations.Change;
using KRAFT.Results.WebApi.Features.Nominations.CheckCandidate;
using KRAFT.Results.WebApi.Features.Nominations.Create;
using KRAFT.Results.WebApi.Features.Nominations.Get;
using KRAFT.Results.WebApi.Features.Nominations.GetAll;
using KRAFT.Results.WebApi.Features.Nominations.GetAwaitingWeighIn;
using KRAFT.Results.WebApi.Features.Nominations.GetMine;
using KRAFT.Results.WebApi.Features.Nominations.GetRegistered;
using KRAFT.Results.WebApi.Features.Nominations.Remove;
using KRAFT.Results.WebApi.Features.Nominations.Withdraw;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal static class NominationServices
{
    internal static IServiceCollection AddNominations(this IServiceCollection services)
    {
        services.AddScoped<GetMeetNominationsHandler>();
        services.AddScoped<CreateNominationHandler>();
        services.AddScoped<ChangeNominationHandler>();
        services.AddScoped<WithdrawNominationHandler>();
        services.AddScoped<GetMeetRegisteredLiftersHandler>();
        services.AddScoped<RemoveNominationHandler>();
        services.AddScoped<GetAllMeetNominationsHandler>();
        services.AddScoped<CheckNominationCandidateHandler>();
        services.AddScoped<GetMyNominationsHandler>();
        services.AddScoped<GetAwaitingWeighInHandler>();

        return services;
    }
}
