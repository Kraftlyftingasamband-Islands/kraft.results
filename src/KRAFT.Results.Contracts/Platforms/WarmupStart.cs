namespace KRAFT.Results.Contracts.Platforms;

// A session's start moved later than announced, in Icelandic time.
public sealed record class WarmupStart(DateTime MovedStart, DateTime AnnouncedStart);
