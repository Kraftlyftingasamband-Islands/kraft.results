namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

internal static class LiveRows
{
    internal const string AnsweredLabel = "Þegar svarað";

    // The list as the server orders it, as when the page is opened.
    internal static LiveList<T> Load<T>(IEnumerable<T> items, Func<T, int> id) =>
        new([.. items.Select(i => new LiveRow<T>(i, LiveRowState.Waiting))], id);

    internal static string? CssClass(LiveRowState state) => state switch
    {
        LiveRowState.New => "claim-row--new",
        LiveRowState.Answered => "claim-row--answered",
        _ => null,
    };
}
