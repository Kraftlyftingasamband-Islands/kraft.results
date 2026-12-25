using KRAFT.Results.Contracts.Users;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Users;

internal static class WaitingRequestCountsAssertions
{
    // The numbers alone; the revision is compared where a test is about it.
    internal static void ShouldHaveNumbers(this WaitingRequestCounts? actual, WaitingRequestCount? club, WaitingRequestCount? kraft)
    {
        actual.ShouldNotBeNull();
        actual.Club.ShouldBe(club);
        actual.Kraft.ShouldBe(kraft);
    }
}
