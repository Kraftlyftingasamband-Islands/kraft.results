using KRAFT.Results.WebApi.Features.Meets;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.Features.Meets;

public sealed class SeasonYearTests
{
    [Fact]
    public void ReturnsCurrentYear_WhenCurrentYearHasEligibleMeet()
    {
        SeasonYear.Choose(2026, currentYearHasEligibleMeet: true).ShouldBe(2026);
    }

    [Fact]
    public void ReturnsPreviousYear_WhenCurrentYearHasNoEligibleMeet()
    {
        SeasonYear.Choose(2026, currentYearHasEligibleMeet: false).ShouldBe(2025);
    }

    [Fact]
    public void ReturnsPreviousYear_OnFirstOfJanuaryBeforeAnyMeetOfTheNewYear()
    {
        DateOnly firstOfJanuary = new(2027, 1, 1);

        int seasonYear = SeasonYear.Choose(firstOfJanuary.Year, currentYearHasEligibleMeet: false);

        seasonYear.ShouldBe(2026);
    }
}
