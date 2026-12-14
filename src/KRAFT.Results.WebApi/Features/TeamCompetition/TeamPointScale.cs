namespace KRAFT.Results.WebApi.Features.TeamCompetition;

internal static class TeamPointScale
{
    internal static readonly IReadOnlyList<int> Values = [12, 9, 8, 7, 6, 5, 4, 3, 2, 1];

    internal static int PointsFor(int place) =>
        place <= 0 || place > Values.Count ? 0 : Values[place - 1];
}
