namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

public enum LiveRowState
{
    Waiting,

    // Arrived while the page was open; it stays marked until the page is opened again.
    New,

    // Answered, withdrawn or lapsed elsewhere while the page was open; it keeps its place without controls.
    Answered,
}
