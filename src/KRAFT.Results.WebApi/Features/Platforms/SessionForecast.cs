using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.WebApi.Features.Platforms;

// What "Dagskrá" shows of a session beside its announced times (DOMAIN.md § Schedule). LiftStarts holds, by group id, the
// lifts each group has yet to begin; ExpectedEnd is null when there is none to show.
internal sealed record class SessionForecast(
    MovedStart? MovedStart,
    DateTime? ExpectedEnd,
    IReadOnlyDictionary<int, IReadOnlyList<MeetScheduleLift>> LiftStarts);
