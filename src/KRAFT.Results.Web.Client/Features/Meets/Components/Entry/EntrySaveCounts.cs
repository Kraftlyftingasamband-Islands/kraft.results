namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// One lifter's fields that are not saved, the requests on their way to the server, and the failed saves whose
// automatic retries are used up.
internal readonly record struct EntrySaveCounts(int Unsaved, int Sending, int RetriesUsedUp);
