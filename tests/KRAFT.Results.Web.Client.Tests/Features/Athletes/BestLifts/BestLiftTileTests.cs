using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.BestLifts;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.BestLifts;

public sealed class BestLiftTileTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void WhenDisciplineIsNone_NameIsSamtala()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(discipline: Discipline.None);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".best-tile-name").TextContent.Trim().ShouldBe("Samtala");
    }

    [Fact]
    public void WhenDisciplineIsSquat_NameIsSquatDisplayName()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(discipline: Discipline.Squat);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".best-tile-name").TextContent.Trim().ShouldBe(Constants.Squat);
    }

    [Fact]
    public void WhenRendered_MetaTextFormatsDateAndBodyWeight()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(
            date: new DateOnly(2024, 3, 15),
            bodyWeight: 82.5m);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".best-tile-meta span").TextContent.Trim().ShouldBe("15.03.2024 · 82,50 kg");
    }

    [Fact]
    public void WhenRendered_ValueIsWeightF1WithKgUnitAndMeetHref()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(weight: 250.5m, meetSlug: "islandsmot-2024");
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        AngleSharp.Dom.IElement valueLink = cut.Find("a.best-tile-value");
        valueLink.GetAttribute("href").ShouldBe("/meets/islandsmot-2024");
        valueLink.TextContent.Trim().ShouldBe("250,5kg");
    }

    [Fact]
    public void WhenIsSingleLift_SingleLiftPillRendersWithCorrectText()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(isSingleLift: true);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".esc-pill--single-lift").TextContent.Trim().ShouldBe(Constants.SingeLift);
    }

    [Fact]
    public void WhenIsNotSingleLift_SingleLiftPillIsAbsent()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(isSingleLift: false);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.FindAll(".esc-pill--single-lift").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenMatchesIsEmpty_RecordPillIsAbsent()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(matches: []);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.FindAll(".esc-pill--record").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenMatchesHasOneEntry_RecordPillShowsTextWithoutCount()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(matches:
        [
            new AthleteRecordMatch("Opinn flokkur", "93 kg", true, false, false),
        ]);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".esc-pill--record").TextContent.Trim().ShouldBe("★ Íslandsmet");
    }

    [Fact]
    public void WhenMatchesHasThreeEntries_RecordPillShowsCountSuffix()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(matches:
        [
            new AthleteRecordMatch("Opinn flokkur", "93 kg", true, false, false),
            new AthleteRecordMatch("Öldungaflokkur 1", "93 kg", true, false, false),
            new AthleteRecordMatch("Öldungaflokkur 2", "93 kg", true, false, false),
        ]);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".esc-pill--record").TextContent.Trim().ShouldBe("★ Íslandsmet ×3");
    }

    [Fact]
    public void WhenMatchesHasOneEntry_RecordPillTooltipRendersAgeCategoryVerbatim()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(matches:
        [
            new AthleteRecordMatch("Opinn flokkur", "93 kg", true, false, false),
        ]);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        string tooltip = cut.Find(".esc-pill--record").GetAttribute("data-tooltip").ShouldNotBeNull();
        tooltip.ShouldBe("Opinn flokkur · 93 kg (kraftlyftingar)");
    }

    [Fact]
    public void WhenMatchesHasMastersLabel_TooltipRendersLabelVerbatim()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(matches:
        [
            new AthleteRecordMatch("Öldungaflokkur 1", "83 kg", true, false, false),
        ]);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        string tooltip = cut.Find(".esc-pill--record").GetAttribute("data-tooltip").ShouldNotBeNull();
        tooltip.ShouldBe("Öldungaflokkur 1 · 83 kg (kraftlyftingar)");
    }

    [Fact]
    public void WhenMatchIsStokGrein_TooltipShowsStokGreinSuffix()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(matches:
        [
            new AthleteRecordMatch("Opinn flokkur", "93 kg", false, true, false),
        ]);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        string tooltip = cut.Find(".esc-pill--record").GetAttribute("data-tooltip").ShouldNotBeNull();
        tooltip.ShouldBe("Opinn flokkur · 93 kg (stök grein)");
    }

    [Fact]
    public void WhenMatchesHasMultipleEntries_TooltipJoinsLinesByNewline()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(matches:
        [
            new AthleteRecordMatch("Opinn flokkur", "93 kg", true, false, false),
            new AthleteRecordMatch("Öldungaflokkur 1", "93 kg", true, false, false),
        ]);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        string tooltip = cut.Find(".esc-pill--record").GetAttribute("data-tooltip").ShouldNotBeNull();
        tooltip.ShouldBe("Opinn flokkur · 93 kg (kraftlyftingar)\nÖldungaflokkur 1 · 93 kg (kraftlyftingar)");
    }

    [Fact]
    public void WhenEmphasisIsSet_TileHasTotalVariantClass()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(discipline: Discipline.None);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet").Add(p => p.Emphasis, true));

        // Assert
        cut.Find(".best-tile").ClassList.ShouldContain("best-tile--total");
    }

    [Fact]
    public void WhenEmphasisIsNotSet_TileHasNoTotalVariantClass()
    {
        // Arrange
        AthletePersonalBest best = BuildBest();
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".best-tile").ClassList.ShouldNotContain("best-tile--total");
    }

    [Fact]
    public void WhenPreviousBestExists_ShowsImprovementLineWithAccessibleLabel()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(weight: 205m, previousBest: new PreviousBest(200m, new DateOnly(2023, 11, 4)));
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.Find(".best-tile-delta [aria-hidden=true]").TextContent.Trim().ShouldBe("▲ +5,0 kg bæting");
        cut.Find(".best-tile-delta .visually-hidden").TextContent.Trim()
            .ShouldBe("Bæting um 5,0 kg frá fyrri besta árangri (04.11.2023)");
    }

    [Fact]
    public void WhenPreviousBestIsNull_ImprovementLineIsAbsent()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(previousBest: null);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.FindAll(".best-tile-delta").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenRendered_ShowsMeetNameAndRecordAwareValueLabel()
    {
        // Arrange
        AthletePersonalBest best = BuildBest(
            discipline: Discipline.None,
            weight: 450m,
            matches: [new AthleteRecordMatch("Opinn flokkur", "93 kg", true, false, false)]);
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Bikarmót 2024"));

        // Assert
        cut.Find(".best-tile-meet").TextContent.Trim().ShouldBe("Bikarmót 2024");
        cut.Find("a.best-tile-value").GetAttribute("aria-label")
            .ShouldBe("Samtala — 450,0 kg — Opinn flokkur · 93 kg (kraftlyftingar)");
    }

    [Fact]
    public void WhenRendered_NameIsHeadingWithoutHrefLink()
    {
        // Arrange
        AthletePersonalBest best = BuildBest();
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.FindAll("a.best-tile-name").Count.ShouldBe(0);
        cut.Find("h3.best-tile-name").ShouldNotBeNull();
    }

    [Fact]
    public void WhenRendered_NoLeadingBadgeIsPresent()
    {
        // Arrange
        AthletePersonalBest best = BuildBest();
        RegisterServices();

        // Act
        IRenderedComponent<BestLiftTile> cut = _context.Render<BestLiftTile>(
            parameters => parameters.Add(p => p.Best, best).Add(p => p.MeetName, "Test Meet"));

        // Assert
        cut.FindAll(".esc-leading").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static AthletePersonalBest BuildBest(
        bool isClassic = true,
        bool isSingleLift = false,
        Discipline discipline = Discipline.Squat,
        decimal weight = 200m,
        string weightCategory = "83 kg",
        decimal bodyWeight = 80m,
        string meetSlug = "kraftlyftingar-2024",
        string meetType = "Kraftlyftingar",
        DateOnly date = default,
        IReadOnlyList<AthleteRecordMatch>? matches = null,
        PreviousBest? previousBest = null)
    {
        if (date == default)
        {
            date = new DateOnly(2024, 3, 15);
        }

        return new AthletePersonalBest(
            IsClassic: isClassic,
            IsSingleLift: isSingleLift,
            Discipline: discipline,
            Weight: weight,
            WeightCategory: weightCategory,
            BodyWeight: bodyWeight,
            MeetSlug: meetSlug,
            MeetType: meetType,
            Date: date,
            Matches: matches ?? [],
            PreviousBest: previousBest,
            TotalBreakdown: null);
    }

    private void RegisterServices()
    {
        _context.AddAuthorization();
    }
}
