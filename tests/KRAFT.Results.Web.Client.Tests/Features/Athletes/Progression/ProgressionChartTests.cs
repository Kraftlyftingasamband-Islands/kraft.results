using System.Globalization;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Progression;
using KRAFT.Results.Web.Client.Tests.Features.Athletes.Career;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Progression;

public sealed class ProgressionChartTests : IDisposable
{
    private const string WidePoints = ".chart-svg--wide .chart-pt";

    private readonly BunitContext _context = new();

    [Fact]
    public void Points_AreOrderedOldestFirstWithOnePointPerMeet()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Nýjast", date: new DateOnly(2025, 3, 1), total: 450m),
            CareerTestData.Participation(meet: "Elst", date: new DateOnly(2023, 3, 1), total: 400m),
            CareerTestData.Participation(meet: "Miðja", date: new DateOnly(2024, 3, 1), total: 420m),
        ];

        // Act
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Assert
        cut.FindAll(WidePoints).Select(p => p.GetAttribute("aria-label")).ShouldBe(
        [
            "400,0 kg, Elst, 01.03.2023, 1. sæti",
            "420,0 kg, Miðja, 01.03.2024, 1. sæti",
            "450,0 kg, Nýjast, 01.03.2025, 1. sæti",
        ]);
    }

    [Fact]
    public void Markers_AreGoldForFirstPlaceAndHollowOtherwise()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), rank: 1),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), rank: 2),
            CareerTestData.Participation(date: new DateOnly(2025, 3, 1), rank: 9),
        ];

        // Act
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Assert
        cut.FindAll($"{WidePoints} .chart-dot")
            .Select(d => d.ClassList.Contains("chart-dot--first"))
            .ShouldBe([true, false, false]);
        cut.Find(".chart-foot").TextContent.ShouldContain("1. sæti");
        cut.Find(".chart-foot").TextContent.ShouldContain("Önnur úrslit");
    }

    [Fact]
    public void OnlyTheHighestPoint_GetsADirectValueLabel()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), total: 400m),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), total: 462.5m),
            CareerTestData.Participation(date: new DateOnly(2025, 3, 1), total: 440m),
        ];

        // Act
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Assert
        IReadOnlyList<IElement> labels = cut.FindAll(".chart-svg--wide .chart-best-label");
        labels.Count.ShouldBe(1);
        labels[0].TextContent.ShouldBe("462,5 kg");
    }

    [Fact]
    public void EveryPoint_IsFocusableAndCarriesTooltipMarkupWithMeetLink()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Fyrsta mót", meetSlug: "fyrsta", date: new DateOnly(2023, 3, 1), bodyWeight: 81.2m, rank: 2),
            CareerTestData.Participation(meet: "Annað mót", meetSlug: "annad", date: new DateOnly(2024, 3, 1), total: 720m),
        ];

        // Act
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Assert
        IReadOnlyList<IElement> points = cut.FindAll(WidePoints);
        points.Count.ShouldBe(2);
        points.ShouldAllBe(p => p.GetAttribute("tabindex") == "0");
        IElement first = points[0];
        first.QuerySelector(".chart-tip-value")!.TextContent.ShouldBe("702,5 kg");
        first.QuerySelector(".chart-tip .chart-tip-meta")!.TextContent.ShouldBe("01.03.2023 · 2. sæti");
        first.QuerySelector(".chart-tip-meet")!.TextContent.ShouldBe("Fyrsta mót");
        first.QuerySelectorAll(".chart-tip-meta")[1].TextContent.ShouldBe("Líkamsþyngd 81,20 kg");
        first.QuerySelector("a.chart-tip-link")!.GetAttribute("href").ShouldBe("/meets/fyrsta");
        points[1].QuerySelector("a.chart-tip-link")!.GetAttribute("href").ShouldBe("/meets/annad");
    }

    [Fact]
    public void Tooltip_LeavesOutTheBodyWeightLineAndClosesUp_WhenTheBodyWeightIsWithheld()
    {
        // Arrange
        List<AthleteParticipation> shown =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), total: 400m),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), total: 720m),
        ];
        List<AthleteParticipation> withheld = [.. shown.Select(p => p with { BodyWeight = null })];
        IElement full = Render(shown).FindAll(WidePoints)[0];

        // Act
        IElement tooltip = Render(withheld).FindAll(WidePoints)[0];

        // Assert
        tooltip.TextContent.ShouldNotContain("Líkamsþyngd");
        tooltip.QuerySelectorAll(".chart-tip-meta").Length.ShouldBe(1);
        BoxHeight(full).ShouldBe(100m);
        BoxHeight(tooltip).ShouldBe(78m);
        LinkOffset(full).ShouldBe(88m);
        LinkOffset(tooltip).ShouldBe(66m);
        GapToPoint(tooltip).ShouldBe(GapToPoint(full));
    }

    [Fact]
    public void Points_HaveNoBlazorEventHandlers()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1)),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1)),
        ];

        // Act
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Assert
        cut.FindAll(".chart-pt, .chart-pt *")
            .SelectMany(e => e.Attributes)
            .Select(a => a.Name)
            .ShouldNotContain(name => name.StartsWith("blazor:", StringComparison.Ordinal));
    }

    [Fact]
    public void MetricSwitch_ReplotsTheSelectedLift()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), bench: 140m),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), bench: 152.5m),
        ];
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Act
        cut.FindAll(".chart-metric").Single(b => b.TextContent.Trim() == "Bekkpressa").Click();

        // Assert
        cut.FindAll(".chart-metric[aria-pressed=true]").Single().TextContent.Trim().ShouldBe("Bekkpressa");
        cut.FindAll($"{WidePoints} .chart-tip-value").Select(t => t.TextContent).ShouldBe(["140,0 kg", "152,5 kg"]);
        cut.Find(".chart-svg--wide .chart-best-label").TextContent.ShouldBe("152,5 kg");
    }

    [Fact]
    public void PointsMetric_PlotsOnlyMeetsWithIpfGlInStig()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2022, 3, 1), ipfPoints: null),
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1), ipfPoints: 80.5m),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1), ipfPoints: 0m),
            CareerTestData.Participation(date: new DateOnly(2025, 3, 1), ipfPoints: 85.12m),
        ];
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Act
        cut.FindAll(".chart-metric").Single(b => b.TextContent.Trim() == "IPF GL").Click();

        // Assert
        cut.FindAll($"{WidePoints} .chart-tip-value").Select(t => t.TextContent).ShouldBe(["80,50 stig", "85,12 stig"]);
    }

    [Fact]
    public void Chart_RendersAWideAndANarrowViewBox()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(date: new DateOnly(2023, 3, 1)),
            CareerTestData.Participation(date: new DateOnly(2024, 3, 1)),
        ];

        // Act
        IRenderedComponent<ProgressionChart> cut = Render(participations);

        // Assert
        cut.Find(".chart-svg--wide").GetAttribute("viewBox").ShouldBe("0 0 760 284");
        cut.Find(".chart-svg--narrow").GetAttribute("viewBox").ShouldBe("0 0 340 272");
        cut.FindAll(".chart-svg--narrow .chart-pt").Count.ShouldBe(2);
    }

    [Fact]
    public void SeeInTable_InvokesTheCallbackAndLinksToTheCareerAnchor()
    {
        // Arrange
        bool invoked = false;
        IRenderedComponent<ProgressionChart> cut = _context.Render<ProgressionChart>(parameters => parameters
            .Add(p => p.Points, ProgressionPoint.Series(
                [CareerTestData.Participation(date: new DateOnly(2023, 3, 1)), CareerTestData.Participation(date: new DateOnly(2024, 3, 1))],
                isClassic: true))
            .Add(p => p.IsClassic, true)
            .Add(p => p.TableHref, "/athletes/a#ferill")
            .Add(p => p.OnShowTable, () => invoked = true));

        // Act
        IElement link = cut.Find(".chart-table-link");
        link.Click();

        // Assert
        link.GetAttribute("href").ShouldBe("/athletes/a#ferill");
        invoked.ShouldBeTrue();
    }

    public void Dispose() => _context.Dispose();

    private static decimal Number(IElement point, string selector, string attribute) =>
        decimal.Parse(point.QuerySelector(selector)!.GetAttribute(attribute)!, CultureInfo.InvariantCulture);

    private static decimal BoxHeight(IElement point) => Number(point, ".chart-tip-bg", "height");

    private static decimal LinkOffset(IElement point) => Number(point, ".chart-tip-link text", "y") - Number(point, ".chart-tip-bg", "y");

    // From the bottom of a tooltip above its point down to the point.
    private static decimal GapToPoint(IElement point) =>
        Number(point, ".chart-hit", "cy") - Number(point, ".chart-tip-bg", "y") - BoxHeight(point);

    private IRenderedComponent<ProgressionChart> Render(IReadOnlyList<AthleteParticipation> participations) =>
        _context.Render<ProgressionChart>(parameters => parameters
            .Add(p => p.Points, ProgressionPoint.Series(participations, isClassic: true))
            .Add(p => p.IsClassic, true)
            .Add(p => p.TableHref, "/athletes/test#ferill"));
}
