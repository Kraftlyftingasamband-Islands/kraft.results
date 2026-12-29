using Shouldly;

namespace KRAFT.Results.Web.Client.Tests;

// Waits for state no render reports, such as what a test's HTTP handler has received; bUnit's WaitForAssertion checks
// again only when the component renders.
internal static class Eventually
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    internal static void Assert(Action assertion)
    {
        if (!SpinWait.SpinUntil(() => Holds(assertion), Timeout))
        {
            assertion();
        }
    }

    private static bool Holds(Action assertion)
    {
        try
        {
            assertion();
            return true;
        }
        catch (ShouldAssertException)
        {
            return false;
        }
    }
}
