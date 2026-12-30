namespace KRAFT.Results.WebApi.Features.Platforms;

// A session ("mótshluti") of a meet: the groups that share one weigh-in and one start, on every platform (DOMAIN.md
// § Groups and platforms). Shown as "Mótshluti {Number}"; the number is the session's order in the meet.
internal sealed class LiftingSession
{
    // For EF Core
    private LiftingSession()
    {
    }

    public int LiftingSessionId { get; private set; }

    public int MeetId { get; private set; }

    public int Number { get; private set; }

    public DateOnly Day { get; private set; }

    // Icelandic time, which is UTC all year. Null until a time is typed; a suggested time is never stored.
    public TimeOnly? WeighInFrom { get; private set; }

    internal DateTime? TypedWeighInFrom => WeighInFrom is TimeOnly time ? Day.ToDateTime(time) : null;

    internal static LiftingSession Create(int meetId, int number, DateOnly day) =>
        new() { MeetId = meetId, Number = number, Day = day };

    internal void Renumber(int number) => Number = number;

    internal void MoveTo(DateOnly day) => Day = day;

    // The column keeps whole seconds and the page whole minutes, so anything finer is cut off.
    internal void WeighInAt(TimeOnly? from) => WeighInFrom = from is TimeOnly time ? new TimeOnly(time.Hour, time.Minute) : null;
}
