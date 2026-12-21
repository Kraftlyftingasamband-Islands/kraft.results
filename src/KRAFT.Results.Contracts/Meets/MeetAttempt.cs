using KRAFT.Results.Contracts;

namespace KRAFT.Results.Contracts.Meets;

public sealed record class MeetAttempt(
    Discipline Discipline,
    short Round,
    decimal Weight,
    bool IsGood)
{
    public IReadOnlyList<string> RecordAgeCategories { get; init; } = [];

    public IReadOnlyList<string> SingleLiftRecordAgeCategories { get; init; } = [];

    public bool IsRecord => RecordAgeCategories.Count != 0 || SingleLiftRecordAgeCategories.Count != 0;
}
