using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Hero;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Hero;

public sealed class AthleteHeroTests : IDisposable
{
    private const string ImageBaseUrl = "https://example.blob.core.windows.net/images";

    private static readonly AthleteDetails DefaultAthlete = new(
        Slug: "jon-jonsson",
        Name: "Jón Jónsson",
        YearOfBirth: 1996,
        Club: "Kraftlyftingafélag Akureyrar",
        ClubSlug: "kfa",
        ClubShortTitle: "KFA",
        ClubLogoImageFilename: null,
        ProfileImageFilename: "jon.jpg",
        AgeCategory: "Opinn flokkur",
        LatestWeightCategory: "-76");

    private readonly BunitContext _context = new();

    public AthleteHeroTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = ImageBaseUrl })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [Fact]
    public void RendersNameAsOnlyH1()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero();

        // Assert
        IReadOnlyList<IElement> headings = cut.FindAll("h1");
        headings.Count.ShouldBe(1);
        headings[0].TextContent.Trim().ShouldBe("Jón Jónsson");
    }

    [Fact]
    public void RendersPhotoWithPinnedAthleteDetailsVariant()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero();

        // Assert
        string src = cut.Find(".hero-photo .athlete-photo img").GetAttribute("src").ShouldNotBeNull();
        src.ShouldBe($"{ImageBaseUrl}/jon.jpg?width=300&height=200&crop=auto");
    }

    [Fact]
    public void ShowsBirthYearTag_WhenYearOfBirthKnown()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero();

        // Assert
        cut.Find(".hero-tag--birth-year").TextContent.Trim().ShouldBe("f. 1996");
    }

    [Fact]
    public void OmitsBirthYearTag_WhenYearOfBirthUnknown()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(athlete: DefaultAthlete with { YearOfBirth = null });

        // Assert
        cut.FindAll(".hero-tag--birth-year").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsLatestWeightCategoryVerbatim_WhenPresent()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero();

        // Assert
        cut.Find(".hero-tag--weight").TextContent.Trim().ShouldBe("-76");
    }

    [Fact]
    public void OmitsWeightCategoryTag_WhenNull()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(athlete: DefaultAthlete with { LatestWeightCategory = null });

        // Assert
        cut.FindAll(".hero-tag--weight").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsAgeCategoryVerbatim_WhenPresent()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero();

        // Assert
        cut.Find(".hero-tag--age").TextContent.Trim().ShouldBe("Opinn flokkur");
    }

    [Fact]
    public void OmitsAgeCategoryTag_WhenNull()
    {
        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(athlete: DefaultAthlete with { AgeCategory = null });

        // Assert
        cut.FindAll(".hero-tag--age").Count.ShouldBe(0);
    }

    [Fact]
    public void Panel_PrefersClassicTotal_OverEquippedTotal()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildTotal(isClassic: false, weight: 497.5m),
            BuildTotal(isClassic: true, weight: 452.5m),
        ];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.Find(".total-panel-label").TextContent.Trim().ShouldBe("Besta samtala · Klassískt");
        cut.Find(".total-panel-value").TextContent.Trim().ShouldBe("452,5");
    }

    [Fact]
    public void Panel_FallsBackToEquippedTotal_WhenNoClassicTotal()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildTotal(isClassic: false, weight: 497.5m)];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.Find(".total-panel-label").TextContent.Trim().ShouldBe("Besta samtala · Með búnaði");
        cut.Find(".total-panel-value").TextContent.Trim().ShouldBe("497,5");
    }

    [Fact]
    public void Panel_IgnoresSingleLiftAndNonTotalBests()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildTotal(isClassic: true, weight: 100m) with { IsSingleLift = true },
            BuildTotal(isClassic: true, weight: 200m) with { Discipline = Discipline.Bench },
            BuildTotal(isClassic: true, weight: 452.5m),
        ];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.Find(".total-panel-value").TextContent.Trim().ShouldBe("452,5");
    }

    [Fact]
    public void Panel_IsAbsent_WhenTotalHasNoBreakdown()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildTotal(isClassic: true, weight: 452.5m) with { TotalBreakdown = null }];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.FindAll(".total-panel").Count.ShouldBe(0);
    }

    [Fact]
    public void Panel_IsAbsent_WhenAthleteHasOnlySingleLiftBests()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildTotal(isClassic: true, weight: 120m) with { Discipline = Discipline.Bench, IsSingleLift = true, TotalBreakdown = null },
        ];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.FindAll(".total-panel").Count.ShouldBe(0);
    }

    [Fact]
    public void Panel_ShowsRecordPillWithCountAndTooltip_WhenTotalHoldsRecords()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildTotal(isClassic: true, weight: 452.5m) with
            {
                Matches =
                [
                    new AthleteRecordMatch("Opinn flokkur", "-76", false, false, false),
                    new AthleteRecordMatch("Unglingaflokkur", "-76", false, false, false),
                ],
            },
        ];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        IElement pill = cut.Find(".total-panel .esc-pill--record");
        pill.TextContent.Trim().ShouldBe("★ Íslandsmet ×2");
        pill.GetAttribute("data-tooltip").ShouldBe("Opinn flokkur · -76\nUnglingaflokkur · -76");
    }

    [Fact]
    public void Panel_OmitsRecordPill_WhenTotalHoldsNoRecord()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildTotal(isClassic: true, weight: 452.5m)];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.FindAll(".total-panel .esc-pill--record").Count.ShouldBe(0);
    }

    [Fact]
    public void Panel_ShowsLiftSplitLabelsWithAbbreviations()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildTotal(isClassic: true, weight: 452.5m)];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        List<string> labels = cut.FindAll(".total-split-label").Select(e => e.TextContent.Trim()).ToList();
        labels.ShouldBe(["HB 165,0", "BP 95,0", "RS 192,5"]);
        cut.Find(".total-bar").GetAttribute("aria-label")
            .ShouldBe("Hnébeygja 165,0 kg, Bekkpressa 95,0 kg, Réttstöðulyfta 192,5 kg");
    }

    [Fact]
    public void Panel_KeepsLabelForZeroLift()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildTotal(isClassic: true, weight: 357.5m) with { TotalBreakdown = new TotalBreakdown(165m, 0m, 192.5m, null) },
        ];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.FindAll(".total-split-label")[1].TextContent.Trim().ShouldBe("BP 0,0");
    }

    [Fact]
    public void Panel_ShowsIpfPoints_WhenPositive()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildTotal(isClassic: true, weight: 452.5m)];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.Find(".total-panel-points").TextContent.Trim().ShouldBe("90,01");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Panel_OmitsIpfPoints_WhenNullOrZero(int? points)
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildTotal(isClassic: true, weight: 452.5m) with { TotalBreakdown = new TotalBreakdown(165m, 95m, 192.5m, points) },
        ];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests);

        // Assert
        cut.FindAll(".total-panel-points").Count.ShouldBe(0);
    }

    [Fact]
    public void Panel_ShowsDateAndLinksToMeetByParticipationName()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildTotal(isClassic: true, weight: 452.5m)];
        List<AthleteParticipation> participations = [BuildParticipation("bikarmot-2026", "Bikarmót 2026")];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests, participations: participations);

        // Assert
        cut.Find(".total-panel-date").TextContent.Trim().ShouldBe("17.10.2026");
        IElement link = cut.Find(".total-panel-meet");
        link.GetAttribute("href").ShouldBe("/meets/bikarmot-2026");
        link.TextContent.Trim().ShouldBe("Bikarmót 2026");
    }

    [Fact]
    public void Panel_MeetLinkFallsBackToGenericText_WhenNoParticipationMatches()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildTotal(isClassic: true, weight: 452.5m)];
        List<AthleteParticipation> participations = [BuildParticipation("annad-mot", "Annað mót")];

        // Act
        IRenderedComponent<AthleteHero> cut = RenderHero(personalBests: bests, participations: participations);

        // Assert
        cut.Find(".total-panel-meet").TextContent.Trim().ShouldBe("Opna mót");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static AthletePersonalBest BuildTotal(bool isClassic, decimal weight) => new(
        IsClassic: isClassic,
        IsSingleLift: false,
        Discipline: Discipline.None,
        Weight: weight,
        WeightCategory: "-76",
        BodyWeight: 74.6m,
        MeetSlug: "bikarmot-2026",
        MeetType: Constants.Powerlifting,
        Date: new DateOnly(2026, 10, 17),
        Matches: [],
        PreviousBest: null,
        TotalBreakdown: new TotalBreakdown(165m, 95m, 192.5m, 90.01m));

    private static AthleteParticipation BuildParticipation(string meetSlug, string meet) => new(
        Date: new DateOnly(2026, 10, 17),
        Meet: meet,
        MeetSlug: meetSlug,
        MeetType: Constants.Powerlifting,
        Club: null,
        ClubSlug: null,
        Rank: 1,
        WeightCategory: "-76",
        AgeCategory: "Opinn flokkur",
        BodyWeight: 74.6m,
        Squat: 165m,
        Benchpress: 95m,
        Deadlift: 192.5m,
        Total: 452.5m,
        Wilks: 0m,
        IpfPoints: 90.01m,
        IsDisqualified: false,
        IsClassic: true,
        CurrentRecordDisciplines: []);

    private IRenderedComponent<AthleteHero> RenderHero(
        AthleteDetails? athlete = null,
        IReadOnlyList<AthletePersonalBest>? personalBests = null,
        IReadOnlyList<AthleteParticipation>? participations = null) =>
        _context.Render<AthleteHero>(parameters => parameters
            .Add(p => p.Athlete, athlete ?? DefaultAthlete)
            .Add(p => p.PersonalBests, personalBests ?? [])
            .Add(p => p.Records, [])
            .Add(p => p.Participations, participations ?? []));
}
