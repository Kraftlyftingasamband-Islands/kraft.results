using System.Text.Json.Serialization;

namespace KRAFT.Results.Contracts.Platforms;

// A lifter's rack settings for the loaders. Heights and blocks are whole numbers 1–99, notes up to 100 characters;
// null means not given. The lift-off is given to every lifter who has not turned it down; it defaults to true so that JSON
// without it, such as that of a platform action stored before the setting existed, reads as "Já".
public sealed record class RackSettings(
    int? SquatRackHeight,
    SquatRackPosition? SquatRackPosition,
    string? SquatNote,
    int? BenchRackHeight,
    int? BenchSafetyHeight,
    int? BenchBlocksCm,
    string? BenchNote,
    bool BenchLiftOff = true)
{
    public static RackSettings None { get; } = new(null, null, null, null, null, null, null);

    // What the screens show: no position or Straight without a squat rack height is not shown (null), a height without
    // a position is Straight. The stored position is never changed by reading.
    [JsonIgnore]
    public SquatRackPosition? ShownSquatRackPosition => (SquatRackPosition, SquatRackHeight) switch
    {
        (null or Platforms.SquatRackPosition.Straight, null) => null,
        (null, _) => Platforms.SquatRackPosition.Straight,
        _ => SquatRackPosition,
    };

    // These settings with the one named taken from the other. An unknown name throws: callers check it first.
    public RackSettings With(RackSetting setting, RackSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return setting switch
        {
            RackSetting.SquatRackHeight => this with { SquatRackHeight = other.SquatRackHeight },
            RackSetting.SquatRackPosition => this with { SquatRackPosition = other.SquatRackPosition },
            RackSetting.SquatNote => this with { SquatNote = other.SquatNote },
            RackSetting.BenchRackHeight => this with { BenchRackHeight = other.BenchRackHeight },
            RackSetting.BenchSafetyHeight => this with { BenchSafetyHeight = other.BenchSafetyHeight },
            RackSetting.BenchBlocksCm => this with { BenchBlocksCm = other.BenchBlocksCm },
            RackSetting.BenchNote => this with { BenchNote = other.BenchNote },
            RackSetting.BenchLiftOff => this with { BenchLiftOff = other.BenchLiftOff },
            _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "Unknown rack setting."),
        };
    }
}
