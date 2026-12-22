namespace KRAFT.Results.Contracts.Meets;

public sealed record class MeetYears(IReadOnlyList<MeetYearCount> Years, DateOnly Today);
