namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubRecordHolder(
    string AthleteSlug,
    string Name,
    string? ProfileImageFilename,
    IReadOnlyList<string> Lifts,
    IReadOnlyList<ClubRecord> Records);
