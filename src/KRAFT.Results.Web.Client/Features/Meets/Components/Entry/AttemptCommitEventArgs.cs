namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// The attemptcommit event, raised by Kraftresults.setupAttemptEntry in app.js when an attempt or place field is left with a
// changed value or verdict, so typing never reaches the server. A place has no verdict.
public sealed class AttemptCommitEventArgs : EventArgs
{
    public string Value { get; set; } = string.Empty;

    public bool Good { get; set; } = true;
}
