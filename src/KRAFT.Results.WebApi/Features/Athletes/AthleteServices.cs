using KRAFT.Results.WebApi.Features.Athletes.Bans.Add;
using KRAFT.Results.WebApi.Features.Athletes.Bans.Correct;
using KRAFT.Results.WebApi.Features.Athletes.Bans.GetEntries;
using KRAFT.Results.WebApi.Features.Athletes.Bans.Remove;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Add;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Correct;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.GetEntries;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory.Remove;
using KRAFT.Results.WebApi.Features.Athletes.Create;
using KRAFT.Results.WebApi.Features.Athletes.CreateForClub;
using KRAFT.Results.WebApi.Features.Athletes.Delete;
using KRAFT.Results.WebApi.Features.Athletes.Get;
using KRAFT.Results.WebApi.Features.Athletes.GetDetails;
using KRAFT.Results.WebApi.Features.Athletes.GetEditDetails;
using KRAFT.Results.WebApi.Features.Athletes.GetKennitala;
using KRAFT.Results.WebApi.Features.Athletes.GetOverview;
using KRAFT.Results.WebApi.Features.Athletes.GetParticipations;
using KRAFT.Results.WebApi.Features.Athletes.GetPersonalBests;
using KRAFT.Results.WebApi.Features.Athletes.GetRecords;
using KRAFT.Results.WebApi.Features.Athletes.SetKennitala;
using KRAFT.Results.WebApi.Features.Athletes.Update;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal static class AthleteServices
{
    internal static IServiceCollection AddAthletes(this IServiceCollection services)
    {
        services.AddScoped<CreateAthleteHandler>();
        services.AddScoped<CreateClubAthleteHandler>();
        services.AddScoped<DeleteAthleteHandler>();
        services.AddScoped<GetAthletesHandler>();
        services.AddScoped<GetAthletesOverviewHandler>();
        services.AddScoped<GetAthleteDetailsHandler>();
        services.AddScoped<GetAthletePersonalBestsHandler>();
        services.AddScoped<GetAthleteEditDetailsHandler>();
        services.AddScoped<GetAthleteRecordsHandler>();
        services.AddScoped<GetAthleteParticipationsHandler>();
        services.AddScoped<GetAthleteClubHistoryHandler>();
        services.AddScoped<GetAthleteClubHistoryEntriesHandler>();
        services.AddScoped<AddClubHistoryEntryHandler>();
        services.AddScoped<CorrectClubHistoryEntryHandler>();
        services.AddScoped<RemoveClubHistoryEntryHandler>();
        services.AddScoped<ResultClubSync>();
        services.AddScoped<GetAthleteBansHandler>();
        services.AddScoped<AddBanHandler>();
        services.AddScoped<CorrectBanHandler>();
        services.AddScoped<RemoveBanHandler>();
        services.AddScoped<UpdateAthleteHandler>();
        services.AddScoped<GetAthleteKennitalaHandler>();
        services.AddScoped<SetAthleteKennitalaHandler>();
        services.AddAthleteClaims();

        return services;
    }
}
