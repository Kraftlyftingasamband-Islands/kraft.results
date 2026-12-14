using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations.ResultCascade;

namespace KRAFT.Results.WebApi.Features.Participations;

internal static class ParticipationServices
{
    internal static IServiceCollection AddParticipations(this IServiceCollection services)
    {
        services.AddScoped<ParticipationResultCascade>();
        services.AddScoped<IDomainEventHandler<AttemptRecordedEvent>, AttemptRecordedEventHandler>();
        services.AddScoped<IDomainEventHandler<BodyWeightChangedEvent>, BodyWeightChangedEventHandler>();
        services.AddScoped<IDomainEventHandler<AgeCategoryChangedEvent>, AgeCategoryChangedEventHandler>();
        services.AddScoped<IDomainEventHandler<BanAddedEvent>, BanAddedEventHandler>();
        services.AddScoped<IDomainEventHandler<MeetResultInputsChangedEvent>, MeetResultInputsChangedEventHandler>();
        services.AddScoped<IDomainEventHandler<AthleteResultInputsChangedEvent>, AthleteResultInputsChangedEventHandler>();

        return services;
    }
}
