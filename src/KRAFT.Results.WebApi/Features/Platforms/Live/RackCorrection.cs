using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// The rack settings before and after a "Breyta" of them.
internal sealed record class RackCorrection(RackSettings Before, RackSettings After)
{
    internal static RackCorrection Of(PlatformAction action) => new(action.Old<RackSettings>(), action.New<RackSettings>());

    // The current settings with each one the correction changed, and nobody has changed since, put back.
    internal RackSettings UndoneIn(RackSettings current) =>
        new(
            Undone(s => s.SquatRackHeight, current),
            Undone(s => s.SquatRackPosition, current),
            Undone(s => s.SquatNote, current),
            Undone(s => s.BenchRackHeight, current),
            Undone(s => s.BenchSafetyHeight, current),
            Undone(s => s.BenchBlocksCm, current),
            Undone(s => s.BenchNote, current),
            Undone(s => s.BenchLiftOff, current));

    // A setting the correction left alone has the same value before and after, so it too keeps its current value.
    private T Undone<T>(Func<RackSettings, T> setting, RackSettings current) =>
        EqualityComparer<T>.Default.Equals(setting(current), setting(After)) ? setting(Before) : setting(current);
}
