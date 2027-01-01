namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// Why the last save of a field did not go through.
internal abstract record SaveFailure
{
    private SaveFailure()
    {
    }

    // The server could not be reached, answered 5xx or stored the same attempt for another request; the save is tried again after a delay.
    internal sealed record Retrying : SaveFailure;

    // The automatic retries are used up; "Reyna aftur" sends it once more.
    internal sealed record RetriesUsedUp : SaveFailure;

    // The server refused the value; sending it again gives the same answer. Message is null when there is none to show.
    internal sealed record Rejected(string? Message) : SaveFailure;
}
