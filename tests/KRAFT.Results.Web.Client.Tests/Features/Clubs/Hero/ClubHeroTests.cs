using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs.Components.Hero;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs.Hero;

public sealed class ClubHeroTests : IDisposable
{
    private const int Year = 2026;

    private static readonly ClubDetails Club = new("armann", "Ármann", "ÁRM", "Glímufélagið Ármann", "ISL", null, 2025, [], []);

    private readonly BunitContext _context = new();

    public ClubHeroTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [Fact]
    public void ShowsShortNameShieldFullTitleAndShortTitle()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(season: null);

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Glímufélagið Ármann");
        cut.Find(".club-hero-short").TextContent.ShouldBe("ÁRM");
        cut.Find(".team-logo--shield .team-logo-fallback-text").TextContent.ShouldBe("ÁRM");
    }

    [Fact]
    public void ShowsWomenThenMenRanks_LinkingToTeamCompetition()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(Season(
            new ClubSeasonStanding(ClubSeasonStanding.Women, 2, 8, 318),
            new ClubSeasonStanding(ClubSeasonStanding.Men, 1, 11, 511)));

        // Assert
        cut.Find(".club-standings-title").TextContent.ShouldBe($"Liðakeppni {Year}");
        IReadOnlyList<IElement> ranks = cut.FindAll(".club-standings-rank");
        ranks.Select(r => r.QuerySelector(".club-standings-division")!.TextContent).ShouldBe(["Konur", "Karlar"]);
        ranks.Select(r => r.QuerySelector(".club-standings-place")!.TextContent).ShouldBe(["2.", "1."]);
        ranks.Select(r => r.QuerySelector(".club-standings-of")!.TextContent).ShouldBe(["sæti af 8", "sæti af 11"]);
        ranks.Select(r => r.QuerySelector(".club-standings-points")!.TextContent).ShouldBe(["318 stig", "511 stig"]);
        ranks.Select(r => r.GetAttribute("href")).ShouldAllBe(href => href == $"/team-competition/{Year}");
    }

    [Fact]
    public void ShowsOneGender_WhenClubIsRankedInOnlyOne()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(Season(new ClubSeasonStanding(ClubSeasonStanding.Men, 3, 5, 40)));

        // Assert
        cut.FindAll(".club-standings-division").Select(d => d.TextContent).ShouldBe(["Karlar"]);
    }

    [Fact]
    public void LabelsCombinedTable_Samanlagt()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(Season(new ClubSeasonStanding(ClubSeasonStanding.Combined, 1, 6, 80)));

        // Assert
        cut.FindAll(".club-standings-division").Select(d => d.TextContent).ShouldBe(["Samanlagt"]);
    }

    [Fact]
    public void HasNoPanel_WhenClubHasNoRank_ButKeepsStrip()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(Season());

        // Assert
        cut.FindAll(".club-standings").Count.ShouldBe(0);
        cut.Find(".stat-strip").ShouldNotBeNull();
    }

    [Fact]
    public void StripShowsAthletesMeetsAndMedalsForYear()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(Season());

        // Assert
        cut.FindAll(".stat-strip dt").Select(d => d.TextContent).ShouldBe([$"Keppendur {Year}", $"Mót {Year}", $"Verðlaun {Year}"]);
        cut.FindAll(".stat-strip .stat-value").Select(d => d.TextContent).ShouldBe(["54", "15"]);
        cut.FindAll(".stat-medal-count").Select(m => m.TextContent).ShouldBe(["41", "34", "12"]);
        cut.FindAll(".stat-medal .visually-hidden").Select(m => m.TextContent.Trim()).ShouldBe(["gull", "silfur", "brons"]);
    }

    [Fact]
    public void StripShowsCurrentRecordCountWithoutYear_WhenClubHoldsRecords()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(Season(), recordCount: 114);

        // Assert
        IElement cell = cut.FindAll(".stat-strip .stat-cell")[^1];
        cell.QuerySelector("dt")!.TextContent.ShouldBe("Gildandi Íslandsmet");
        cell.QuerySelector(".stat-value")!.TextContent.ShouldBe("114");
    }

    [Fact]
    public void StripHasNoRecordCell_WhenClubHoldsNoRecords()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(Season(), recordCount: 0);

        // Assert
        cut.FindAll(".stat-strip dt").Select(d => d.TextContent).ShouldNotContain("Gildandi Íslandsmet");
    }

    [Fact]
    public void HasNoPanelOrStrip_WhenSeasonHasNoResults()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(new ClubSeason(Year, 0, 0, 0, 0, 0, [], [], [], []));

        // Assert
        cut.FindAll(".club-standings").Count.ShouldBe(0);
        cut.FindAll(".stat-strip").Count.ShouldBe(0);
    }

    [Fact]
    public void HasNoPanelOrStrip_WhileSeasonIsUnknown()
    {
        // Act
        IRenderedComponent<ClubHero> cut = Render(season: null);

        // Assert
        cut.FindAll(".club-standings").Count.ShouldBe(0);
        cut.FindAll(".stat-strip").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static ClubSeason Season(params ClubSeasonStanding[] standings) =>
        new(Year, 54, 15, 41, 34, 12, standings, [], [], []);

    private IRenderedComponent<ClubHero> Render(ClubSeason? season, int recordCount = 0) =>
        _context.Render<ClubHero>(p => p
            .Add(c => c.Club, Club)
            .Add(c => c.Season, season)
            .Add(c => c.RecordCount, recordCount));
}
