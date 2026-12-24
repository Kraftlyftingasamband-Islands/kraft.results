namespace KRAFT.Results.Contracts.Users;

// Requests waiting on an answer, and the last day to answer the one that lapses first; null when none of them lapse.
public sealed record class WaitingRequestCount(int Count, DateOnly? NextDeadline);
