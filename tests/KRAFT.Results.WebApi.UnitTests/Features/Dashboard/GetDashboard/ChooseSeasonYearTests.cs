using KRAFT.Results.WebApi.Features.Dashboard.GetDashboard;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Dashboard.GetDashboard;

public sealed class ChooseSeasonYearTests
{
    [Fact]
    public void ReturnsCurrentYear_WhenCurrentYearHasEligibleMeet()
    {
        GetDashboardHandler.ChooseSeasonYear(2026, currentYearHasEligibleMeet: true).ShouldBe(2026);
    }

    [Fact]
    public void ReturnsPreviousYear_WhenCurrentYearHasNoEligibleMeet()
    {
        GetDashboardHandler.ChooseSeasonYear(2026, currentYearHasEligibleMeet: false).ShouldBe(2025);
    }

    [Fact]
    public void ReturnsPreviousYear_OnFirstOfJanuaryBeforeAnyMeetOfTheNewYear()
    {
        DateOnly firstOfJanuary = new(2027, 1, 1);

        int seasonYear = GetDashboardHandler.ChooseSeasonYear(firstOfJanuary.Year, currentYearHasEligibleMeet: false);

        seasonYear.ShouldBe(2026);
    }
}
