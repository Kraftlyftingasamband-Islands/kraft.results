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
        services.AddScoped<CommittedResultCascade>();
        services.AddScoped<IDomainEventHandler<AttemptRecordedEvent>, AttemptRecordedEventHandler>();
        services.AddScoped<IDomainEventHandler<ParticipationDetailsChangedEvent>, ParticipationDetailsChangedEventHandler>();
        services.AddScoped<IDomainEventHandler<BansChangedEvent>, BansChangedEventHandler>();
        services.AddScoped<IDomainEventHandler<MeetResultInputsChangedEvent>, MeetResultInputsChangedEventHandler>();
        services.AddScoped<IDomainEventHandler<AthleteResultInputsChangedEvent>, AthleteResultInputsChangedEventHandler>();

        return services;
    }
}
