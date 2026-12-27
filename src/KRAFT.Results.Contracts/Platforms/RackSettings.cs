namespace KRAFT.Results.Contracts.Platforms;

// A lifter's rack settings for the loaders. Heights and blocks are whole numbers 1–99, notes up to 100 characters;
// null means not given.
public sealed record class RackSettings(
    int? SquatRackHeight,
    SquatRackPosition? SquatRackPosition,
    string? SquatNote,
    int? BenchRackHeight,
    int? BenchSafetyHeight,
    int? BenchBlocksCm,
    string? BenchNote)
{
    public static RackSettings None { get; } = new(null, null, null, null, null, null, null);
}
