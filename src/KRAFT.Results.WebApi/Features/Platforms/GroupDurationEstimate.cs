namespace KRAFT.Results.WebApi.Features.Platforms;

// How long one lift of one group takes (DOMAIN.md § Schedule). The factors come from KRAFT's streams set against its
// timetables: about 1.1 minutes per attempt in a meet of several lifts, 1.4 in a meet of one. Small groups lose time
// waiting between rounds, so 5, 4 and at most 3 lifters add 1, 2 or 3 minutes per round.
internal static class GroupDurationEstimate
{
    internal const int Rounds = 3;

    private const decimal SeveralLiftsFactor = 1.1m;
    private const decimal OneLiftFactor = 1.4m;
    private const decimal RoundToMinutes = 5m;

    internal static TimeSpan ForOneLift(int lifters, int lifts)
    {
        if (lifters <= 0)
        {
            return TimeSpan.Zero;
        }

        decimal factor = lifts > 1 ? SeveralLiftsFactor : OneLiftFactor;
        decimal minutes = (lifters * Rounds * factor) + (Rounds * ExtraMinutesPerRound(lifters));
        decimal rounded = Math.Round(minutes / RoundToMinutes, MidpointRounding.AwayFromZero) * RoundToMinutes;

        return TimeSpan.FromMinutes((double)rounded);
    }

    private static int ExtraMinutesPerRound(int lifters) => lifters switch
    {
        <= 3 => 3,
        4 => 2,
        5 => 1,
        _ => 0,
    };
}
