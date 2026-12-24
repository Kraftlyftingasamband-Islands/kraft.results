using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

public sealed class WaitingRequestsTextTests
{
    [Theory]
    [InlineData(false, 0, "Opna valmynd")]
    [InlineData(false, 4, "Opna valmynd, 4 beiðnir bíða")]
    [InlineData(false, 1, "Opna valmynd, 1 beiðni bíður")]
    [InlineData(true, 4, "Loka valmynd")]
    public void TogglerLabel_GivesTheMeaningOfTheSum(bool isOpen, int total, string expected) =>
        WaitingRequestsText.TogglerLabel(isOpen, total).ShouldBe(expected);

    [Theory]
    [InlineData(1, "1 beiðni bíður")]
    [InlineData(2, "2 beiðnir bíða")]
    public void Waiting_IsSingularOnlyForOne(int count, string expected) =>
        WaitingRequestsText.Waiting(count).ShouldBe(expected);
}
