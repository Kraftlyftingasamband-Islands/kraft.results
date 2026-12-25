namespace KRAFT.Results.Contracts.Users;

// Club is what waits on the club the caller administers, Kraft what waits on KRAFT; each is null for a caller who cannot answer it.
// Revision changes whenever the set of requests and claims the caller can answer changes, even when no number does,
// so open lists know to fetch again. Answers are the caller's unseen answers as an athlete, newest first.
public sealed record class WaitingRequestCounts(WaitingRequestCount? Club, WaitingRequestCount? Kraft, string Revision, IReadOnlyList<UnseenAnswer> Answers)
{
    public IReadOnlyList<UnseenAnswer> Answers { get; init; } = Answers ?? [];

    // The answers compare by content, so the stream sends, and the Web host applies, only real changes.
    public bool Equals(WaitingRequestCounts? other) =>
        other is not null
        && Club == other.Club
        && Kraft == other.Kraft
        && Revision == other.Revision
        && Answers.SequenceEqual(other.Answers);

    public override int GetHashCode() => HashCode.Combine(Club, Kraft, Revision, Answers.Count);
}
