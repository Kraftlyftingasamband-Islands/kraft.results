namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

public sealed record class LiveRow<T>(T Item, LiveRowState State)
{
    public bool IsAnswered => State == LiveRowState.Answered;

    public LiveRow<TOut> Map<TOut>(Func<T, TOut> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new LiveRow<TOut>(map(Item), State);
    }
}
