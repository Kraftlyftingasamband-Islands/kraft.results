namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

/// <summary>
/// A list of waiting requests or claims kept up to date while it is open, without moving a row under the admin's
/// finger: rows on screen keep their place and take the fresh data, new items go at the bottom, and items that no
/// longer wait stay where they were, marked answered. Opening the page again starts from the server's order.
/// </summary>
public sealed class LiveList<T>
{
    private readonly Func<T, int> _id;

    internal LiveList(IReadOnlyList<LiveRow<T>> rows, Func<T, int> id)
    {
        Rows = rows;
        _id = id;
    }

    public IReadOnlyList<LiveRow<T>> Rows { get; }

    // Matches the number in the menu, which counts only what still waits.
    public int WaitingCount => Rows.Count(r => !r.IsAnswered);

    // Someone else changed what waits: items no longer waiting are marked answered.
    public LiveList<T> Merge(IEnumerable<T> fresh) => MergeWith(fresh, dropGone: false);

    // The admin's own action changed what waits: an item the admin answered leaves the list, as it always has.
    public LiveList<T> Reload(IEnumerable<T> fresh) => MergeWith(fresh, dropGone: true);

    private LiveList<T> MergeWith(IEnumerable<T> fresh, bool dropGone)
    {
        List<T> freshItems = [.. fresh];
        Dictionary<int, T> freshById = freshItems.ToDictionary(_id);
        HashSet<int> shown = [];
        List<LiveRow<T>> rows = [];

        foreach (LiveRow<T> row in Rows)
        {
            int id = _id(row.Item);
            shown.Add(id);

            if (freshById.TryGetValue(id, out T? item))
            {
                rows.Add(new LiveRow<T>(item, row.IsAnswered ? LiveRowState.Waiting : row.State));
            }
            else if (row.IsAnswered || !dropGone)
            {
                rows.Add(row with { State = LiveRowState.Answered });
            }
        }

        rows.AddRange(freshItems.Where(i => !shown.Contains(_id(i))).Select(i => new LiveRow<T>(i, LiveRowState.New)));

        return new LiveList<T>(rows, _id);
    }
}
