using System.Diagnostics;

namespace KRAFT.Results.Web.Client.Tests;

// Waits for state no render reports, such as what a test's HTTP handler has received; bUnit's WaitForAssertion checks
// again only when the component renders.
internal static class Eventually
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(10);

    internal static void Assert(Action assertion)
    {
        if (!SpinWait.SpinUntil(() => Holds(assertion), Timeout))
        {
            assertion();
        }
    }

    internal static async Task AssertAsync(Action assertion)
    {
        CancellationToken cancellationToken = Xunit.TestContext.Current.CancellationToken;
        long started = Stopwatch.GetTimestamp();

        while (!Holds(assertion))
        {
            if (Stopwatch.GetElapsedTime(started) >= Timeout)
            {
                assertion();
                return;
            }

            await Task.Delay(RetryDelay, cancellationToken);
        }
    }

    private static bool Holds(Action assertion)
    {
        try
        {
            assertion();
            return true;
        }
#pragma warning disable CA1031 // Any exception means not yet; the try after the timeout throws it to the test
        catch (Exception)
        {
            return false;
        }
#pragma warning restore CA1031
    }
}
