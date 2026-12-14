using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Meets;

internal sealed record class MeetResultInputsChangedEvent(int MeetId, bool CalcPlacesTurnedOff) : IDomainEvent;
