namespace KRAFT.Results.Contracts.Rankings;

/// <summary>
/// The lifted weight that scores <paramref name="Points"/> along a range of body weights.
/// </summary>
public sealed record class EqualPointsLine(int Points, IReadOnlyList<EqualPointsLinePoint> Path);
