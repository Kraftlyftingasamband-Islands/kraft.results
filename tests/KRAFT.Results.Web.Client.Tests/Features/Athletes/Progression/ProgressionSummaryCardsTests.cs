using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Progression;
using KRAFT.Results.Web.Client.Tests.Features.Athletes.Career;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Progression;

public sealed class ProgressionSummaryCardsTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void TotalCard_ShowsBestMinusFirstTotalAndTheRange()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), total: 400m),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), total: 452.5m),
            CareerTestData.Participation(date: new DateOnly(2025, 3, 1), total: 440m),
        ];

        // Act
        IReadOnlyList<IElement> cards = Render(participations);

        // Assert
        cards[0].QuerySelector(".gain-title")!.TextContent.ShouldBe("Framför í samtölu");
        cards[0].QuerySelector(".gain-value")!.TextContent.ShouldBe("+52,5 kg");
        cards[0].QuerySelector(".gain-range")!.TextContent.ShouldBe("400,0 → 452,5 kg");
    }

    [Fact]
    public void PointsCard_StartsFromTheOldestMeetWithIpfGl()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2022, 3, 1), ipfPoints: null),
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), ipfPoints: 79.54m),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), ipfPoints: 90.01m),
        ];

        // Act
        IReadOnlyList<IElement> cards = Render(participations);

        // Assert
        cards[1].QuerySelector(".gain-title")!.TextContent.ShouldBe("Framför í IPF GL-stigum");
        cards[1].QuerySelector(".gain-value")!.TextContent.ShouldBe("+10,47 stig");
        cards[1].QuerySelector(".gain-range")!.TextContent.ShouldBe("79,54 → 90,01 stig");
    }

    [Fact]
    public void PointsCard_ShowsDashWhenFewerThanTwoMeetsHaveIpfGl()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), ipfPoints: null),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), ipfPoints: 90.01m),
        ];

        // Act
        IReadOnlyList<IElement> cards = Render(participations);

        // Assert
        cards[1].QuerySelector(".gain-value")!.TextContent.ShouldBe("–");
        cards[1].QuerySelector(".gain-range").ShouldBeNull();
    }

    [Fact]
    public void TotalCard_ShowsNoPlusSignWhenTheFirstTotalIsTheBest()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), total: 500m),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), total: 480m),
        ];

        // Act
        IReadOnlyList<IElement> cards = Render(participations);

        // Assert
        cards[0].QuerySelector(".gain-value")!.TextContent.ShouldBe("0,0 kg");
    }

    public void Dispose() => _context.Dispose();

    private IReadOnlyList<IElement> Render(IReadOnlyList<AthleteParticipation> participations) =>
        _context.Render<ProgressionSummaryCards>(parameters => parameters
            .Add(p => p.Points, ProgressionPoint.Series(participations, isClassic: true)))
            .FindAll(".gain-card");
}
