namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubRecord(
    string Lift,
    bool IsClassic,
    decimal Weight,
    string WeightCategory,
    string AgeCategory,
    DateOnly Date,
    string MeetSlug);
