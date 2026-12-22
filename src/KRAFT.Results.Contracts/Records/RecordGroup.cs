namespace KRAFT.Results.Contracts.Records;

public sealed record class RecordGroup(
    string Category,
    string Lift,
    IReadOnlyList<RecordEntry> Records);
