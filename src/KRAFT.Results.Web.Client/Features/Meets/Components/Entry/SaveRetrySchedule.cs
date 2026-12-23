using System.Security.Cryptography;

namespace KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

// Delays before the automatic retries of a failed save: about 1, 2 and 4 seconds, each spread by up to 20 %
// so saves that failed together do not all come back at once.
internal static class SaveRetrySchedule
{
    internal const int MaxRetries = 3;

    private const int SpreadPerMille = 200;

    internal static TimeSpan Delay(int retry)
    {
        int spread = RandomNumberGenerator.GetInt32(-SpreadPerMille, SpreadPerMille + 1);
        return TimeSpan.FromMilliseconds((1 << retry) * (1000 + spread));
    }
}
