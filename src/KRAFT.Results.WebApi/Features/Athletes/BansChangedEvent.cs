using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal sealed record class BansChangedEvent(int AthleteId, DateOnly From, DateOnly To) : IDomainEvent;
