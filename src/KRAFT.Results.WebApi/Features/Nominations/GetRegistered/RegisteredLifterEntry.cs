using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.WebApi.Features.Nominations.GetRegistered;

internal sealed record class RegisteredLifterEntry(int? LiftingGroupId, MeetRegisteredLifter Lifter);
