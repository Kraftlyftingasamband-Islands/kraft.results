namespace KRAFT.Results.Contracts.Platforms;

// A group of the current session on the platform, as the printed order sheets need it.
public sealed record class PlatformSessionGroup(int GroupNumber, IReadOnlyList<PlatformSessionLifter> Lifters);
