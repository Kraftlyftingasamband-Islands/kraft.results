using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal sealed record class AthleteResultInputsChangedEvent(int AthleteId) : IDomainEvent;
