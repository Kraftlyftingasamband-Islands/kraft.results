using System.Net;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Athletes;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class AthleteDetailsPageTests : IDisposable
{
    private const string ImageBaseUrl = "https://example.blob.core.windows.net/images";

    private static readonly List<AthleteClubHistoryEntry> ClubHistory =
    [
        new("Stjarnan", "stjarnan", "STJ", null, StartYear: 2024, EndYear: null),
        new("Massi", "massi", "MAS", null, StartYear: 2024, EndYear: 2024),
        new("\u00c1rmann", "armann", "\u00c1RM", null, StartYear: 2019, EndYear: 2024),
    ];

    private readonly BunitContext _context = new();
    private AthleteDetailsPageMockHandler? _handler;
    private SlugSwitchHandler? _slugSwitchHandler;

    [Fact]
    public void ClubHistory_ShowsEachClubAsPillLinkingToItsPage()
    {
        // Arrange
        RegisterHttpClient(clubHistory: ClubHistory);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#felog").Count.ShouldBe(1));
        cut.FindAll(".club-history-table tbody a.club-pill").Select(a => (a.GetAttribute("href"), a.QuerySelector(".club-pill-name")!.TextContent.Trim())).ShouldBe(
        [
            ("/teams/stjarnan", "Stjarnan"),
            ("/teams/massi", "Massi"),
            ("/teams/armann", "Ármann"),
        ]);
    }

    [Fact]
    public void SetsBrowserTabTitle_ToTheAthleteName()
    {
        // Arrange
        RegisterHttpClient(athlete: new AthleteDetails("test-athlete", "Jóna Þórsdóttir", 1990, null, null, null, null, null, "Opinn flokkur", "-83"));

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            RenderFragment title = cut.FindComponent<PageTitle>().Instance.ChildContent!;
            WebUtility.HtmlDecode(_context.Render(title).Markup).ShouldBe("Jóna Þórsdóttir");
        });
    }

    [Fact]
    public void ClubHistory_ShowsOpenPeriodSingleYearAndYearRange()
    {
        // Arrange
        RegisterHttpClient(clubHistory: ClubHistory);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#felog").Count.ShouldBe(1));
        cut.FindAll(".club-history-table tbody td").Select(td => td.TextContent.Trim()).ShouldBe(
        [
            "2024\u2013",
            "2024",
            "2019\u20132024",
        ]);
    }

    [Fact]
    public void ClubHistory_SectionFollowsCareerSection()
    {
        // Arrange
        RegisterHttpClient(
            participations: [Career.CareerTestData.Participation(date: new DateOnly(2024, 3, 1))],
            clubHistory: ClubHistory);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#felog").Count.ShouldBe(1));
        cut.FindAll("h2#ferill, h2#felog").Select(h => h.Id).ShouldBe(["ferill", "felog"]);
    }

    [Fact]
    public void ClubHistory_AddsFelogNavLinkAfterFerill()
    {
        // Arrange
        RegisterHttpClient(
            participations: [Career.CareerTestData.Participation(date: new DateOnly(2024, 3, 1))],
            clubHistory: ClubHistory);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#felog").Count.ShouldBe(1));
        cut.FindAll("a.section-nav-link").Select(a => (a.TextContent.Trim(), a.GetAttribute("href"))).ShouldBe(
        [
            ("Ferill", "/athletes/test-athlete#ferill"),
            ("Félög", "/athletes/test-athlete#felog"),
        ]);
    }

    [Fact]
    public void ClubHistory_ShowsSectionNav_WhenOnlyClubHistoryExists()
    {
        // Arrange
        RegisterHttpClient(clubHistory: ClubHistory);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#felog").Count.ShouldBe(1));
        cut.FindAll("a.section-nav-link").Select(a => a.TextContent.Trim()).ShouldBe(["Félög"]);
    }

    [Fact]
    public void ClubHistory_SectionAndNavLinkAreAbsent_WhenHistoryIsEmpty()
    {
        // Arrange
        RegisterHttpClient(participations: [Career.CareerTestData.Participation(date: new DateOnly(2024, 3, 1))]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#ferill").Count.ShouldBe(1));
        cut.FindAll("#felog").Count.ShouldBe(0);
        cut.FindAll("a.section-nav-link").Select(a => a.TextContent.Trim()).ShouldNotContain("Félög");
    }

    [Fact]
    public void ClubHistory_ShowsSectionAndNavLinkToAdmin_WhenHistoryIsEmpty()
    {
        // Arrange
        RegisterHttpClient(isAdmin: true);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#felog").Count.ShouldBe(1));
        cut.Find("#add-club-history-entry").TextContent.ShouldBe("Skrá félagaskipti");
        cut.FindAll("a.section-nav-link").Select(a => a.TextContent.Trim()).ShouldBe(["Félög", "Keppnisbönn"]);
    }

    [Fact]
    public void ClubHistory_ShowsAdminEntriesWithExactDates_ForAdmin()
    {
        // Arrange
        RegisterHttpClient(
            isAdmin: true,
            clubHistory: ClubHistory,
            adminClubHistory:
            [
                new(7, 4, "Breiðablik", "breidablik", "BRE", null, new DateOnly(2027, 1, 1), false, false, 2027, null),
                new(6, 3, "Stjarnan", "stjarnan", "STJ", null, new DateOnly(2024, 10, 22), false, true, 2024, 2026),
            ]);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".club-history-detail").Select(d => d.TextContent).ShouldBe(
        [
            "Frá 01.01.2027",
            "Frá 22.10.2024 · Undanþága stjórnar",
        ]));
        cut.FindAll(".club-history-table tbody td.club-history-period").Select(td => td.TextContent.Trim()).ShouldBe(["2027\u2013", "2024\u20132026"]);
    }

    [Fact]
    public void ClubHistory_HeroShowsNewClub_AfterAdminRecordsASwitch()
    {
        // Arrange
        RegisterHttpClient(
            isAdmin: true,
            adminClubHistory:
            [
                new(6, 3, "Test Club", "test-club", "TCL", null, new DateOnly(2020, 1, 1), false, false, 2020, null),
            ],
            clubOptions: [new ClubOption(4, "Breiðablik")],
            athleteAfterClubHistoryChange: AthleteDetailsPageMockHandler.AthleteWithNoClub() with
            {
                Club = "Breiðablik",
                ClubSlug = "breidablik",
                ClubShortTitle = "BRE",
            });
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.Find("#add-club-history-entry"));
        cut.Find("#add-club-history-entry").Click();
        cut.Find("#add-club-history-dialog-club").Change("4");
        cut.Find("#add-club-history-dialog-date").Change("2024-10-01");

        // Act
        cut.Find("#add-club-history-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".hero .club-pill-name").TextContent.Trim().ShouldBe("Breiðablik"));
    }

    [Fact]
    public void ClubHistory_ShowsNoAdminActions_ForVisitor()
    {
        // Arrange
        RegisterHttpClient(clubHistory: ClubHistory);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#felog").Count.ShouldBe(1));
        cut.FindAll("#add-club-history-entry").ShouldBeEmpty();
        cut.FindAll(".club-history-edit").ShouldBeEmpty();
        cut.FindAll(".club-history-detail").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNewAthlete_WhenSlugChanges()
    {
        // Arrange
        RegisterSlugSwitchClient();
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "athlete-a"));
        cut.WaitForAssertion(() => cut.Find("#athlete-name").TextContent.ShouldBe("athlete-a"));

        // Act
        cut.Render(parameters => parameters.Add(p => p.Slug, "athlete-b"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("#athlete-name").TextContent.ShouldBe("athlete-b"));
        _slugSwitchHandler!.RequestedPaths.ShouldContain("/athletes/athlete-b");
    }

    [Fact]
    public void ResetsEquipmentAndCareerTab_WhenSlugChanges()
    {
        // Arrange
        RegisterSlugSwitchClient();
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "athlete-a"));
        cut.WaitForAssertion(() => cut.Find("#ferill-tab-0"));
        cut.FindAll(".equipment-switch button")[1].Click();
        cut.Find("#ferill-tab-0").Click();
        cut.Find("#ferill-tab-0").GetAttribute("aria-selected").ShouldBe("true");
        cut.FindAll(".equipment-switch button")[1].GetAttribute("aria-pressed").ShouldBe("true");

        // Act
        cut.Render(parameters => parameters.Add(p => p.Slug, "athlete-b"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#athlete-name").TextContent.ShouldBe("athlete-b");
            cut.FindAll(".equipment-switch button")[0].GetAttribute("aria-pressed").ShouldBe("true");
            cut.Find("#ferill-tab-allt").GetAttribute("aria-selected").ShouldBe("true");
        });
    }

    [Fact]
    public async Task KeepsNewAthleteAndEquipment_WhenResponseForPreviousAthleteArrivesLate()
    {
        // Arrange
        RegisterSlugSwitchClient(holdSlug: "athlete-a", equippedOnlySlugs: ["athlete-a"]);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "athlete-a"));
        cut.Render(parameters => parameters.Add(p => p.Slug, "athlete-b"));
        await cut.WaitForAssertionAsync(() => cut.Find("#athlete-name").TextContent.ShouldBe("athlete-b"));
        cut.FindAll(".equipment-switch button")[0].GetAttribute("aria-pressed").ShouldBe("true");

        // Act
        _slugSwitchHandler!.Release();
        await Task.Delay(200, Xunit.TestContext.Current.CancellationToken);

        // Assert
        cut.Find("#athlete-name").TextContent.ShouldBe("athlete-b");
        cut.FindAll(".equipment-switch button")[0].GetAttribute("aria-pressed").ShouldBe("true");
    }

    [Fact]
    public void RecordsTable_ShowsSingleLiftPillInRow_WhenIsSingleLift()
    {
        // Arrange
        List<AthleteRecord> records =
        [
            new(
                Date: new DateOnly(2024, 3, 15),
                IsClassic: true,
                IsSingleLift: true,
                IsWithinPowerlifting: false,
                IsStandaloneDiscipline: false,
                WeightCategory: "83 kg",
                AgeCategory: "Open",
                Type: Constants.Bench,
                Weight: 150.0m,
                Meet: "Test Meet",
                MeetSlug: "test-meet"),
        ];

        RegisterHttpClient(records: records);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            List<string> slPills = cut.FindAll("#islandsmet ~ .records-tables tbody th[scope=row] .esc-pill--single-lift")
                .Select(e => e.TextContent.Trim())
                .ToList();

            slPills.ShouldContain(Constants.SingeLift);
        });
    }

    [Fact]
    public void RecordsTable_DoesNotShowSingleLiftPillInRow_WhenIsNotSingleLift()
    {
        // Arrange
        List<AthleteRecord> records =
        [
            new(
                Date: new DateOnly(2024, 3, 15),
                IsClassic: true,
                IsSingleLift: false,
                IsWithinPowerlifting: false,
                IsStandaloneDiscipline: false,
                WeightCategory: "83 kg",
                AgeCategory: "Open",
                Type: Constants.Total,
                Weight: 600.0m,
                Meet: "Test Meet",
                MeetSlug: "test-meet"),
        ];

        RegisterHttpClient(records: records);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".records-tables tbody th[scope=row]").TextContent.Trim().ShouldBe(Constants.Total);
            cut.FindAll(".records-tables .esc-pill--single-lift").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void WhenPbHoldsOneRecord_ShowsRecordPill()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.Squat,
                Weight: 200.0m,
                WeightCategory: "93 kg",
                BodyWeight: 90.5m,
                MeetSlug: "test-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches:
                [
                    new AthleteRecordMatch("Opinn flokkur", "93 kg", false, false, false),
                ],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".best-tile .esc-pill--record").TextContent.Trim().ShouldBe("★ Íslandsmet");
        });
    }

    [Fact]
    public void WhenPbHoldsMultipleRecords_ShowsCountSuffix()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.None,
                Weight: 600.0m,
                WeightCategory: "93 kg",
                BodyWeight: 90.5m,
                MeetSlug: "test-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches:
                [
                    new AthleteRecordMatch("Opinn flokkur", "93 kg", false, false, false),
                    new AthleteRecordMatch("Unglingaflokkur", "93 kg", false, false, false),
                ],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".best-tile .esc-pill--record").TextContent.Trim().ShouldBe("★ Íslandsmet ×2");
        });
    }

    [Fact]
    public void WhenPbHoldsMultipleRecords_TooltipShowsMultipleLines()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.None,
                Weight: 600.0m,
                WeightCategory: "93 kg",
                BodyWeight: 90.5m,
                MeetSlug: "test-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches:
                [
                    new AthleteRecordMatch("Opinn flokkur", "93 kg", false, false, false),
                    new AthleteRecordMatch("Unglingaflokkur", "93 kg", false, false, false),
                ],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            string tooltip = cut.Find(".best-tile .esc-pill--record").GetAttribute("data-tooltip").ShouldNotBeNull();
            tooltip.ShouldBe("Opinn flokkur · 93 kg\nUnglingaflokkur · 93 kg");
        });
    }

    [Fact]
    public void WhenPbHoldsNoRecord_ShowsNoRecordPill()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.Squat,
                Weight: 200.0m,
                WeightCategory: "93 kg",
                BodyWeight: 90.5m,
                MeetSlug: "test-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches: [],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".best-tile").Count.ShouldBeGreaterThan(0);
            cut.FindAll(".esc-pill--record").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void WhenPbHoldsMastersRecord_TooltipRendersLabelVerbatim()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.Squat,
                Weight: 200.0m,
                WeightCategory: "93 kg",
                BodyWeight: 90.5m,
                MeetSlug: "test-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches:
                [
                    new AthleteRecordMatch("Öldungaflokkur 1", "93 kg", true, false, false),
                ],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            string tooltip = cut.Find(".best-tile .esc-pill--record").GetAttribute("data-tooltip").ShouldNotBeNull();
            tooltip.ShouldBe("Öldungaflokkur 1 · 93 kg (kraftlyftingar)");
        });
    }

    [Fact]
    public void WhenClassicAndEquipmentPbsBothExist_RendersSwitchStartingOnClassic()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: false,
                IsSingleLift: false,
                Discipline: Discipline.Squat,
                Weight: 150.0m,
                WeightCategory: "83 kg",
                BodyWeight: 80.0m,
                MeetSlug: "equipped-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2023, 1, 1),
                Matches: [],
                PreviousBest: null,
                TotalBreakdown: null),
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.Squat,
                Weight: 200.0m,
                WeightCategory: "83 kg",
                BodyWeight: 80.0m,
                MeetSlug: "classic-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches: [],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<AngleSharp.Dom.IElement> buttons = cut.FindAll(".equipment-switch button");
            buttons.Count.ShouldBe(2);
            buttons[0].TextContent.Trim().ShouldBe("Klassískt");
            buttons[0].GetAttribute("aria-pressed").ShouldBe("true");
            buttons[1].TextContent.Trim().ShouldBe("Með búnaði");
            buttons[1].GetAttribute("aria-pressed").ShouldBe("false");
            cut.FindAll(".best-tile").Count.ShouldBe(1);
            cut.Find(".best-tile-value").GetAttribute("href").ShouldBe("/meets/classic-meet");
        });
    }

    [Fact]
    public void WhenOnlyOneEquipmentExists_RendersEquipmentHeadingWithoutSwitch()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.Squat,
                Weight: 200.0m,
                WeightCategory: "83 kg",
                BodyWeight: 80.0m,
                MeetSlug: "classic-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches: [],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement heading = cut.Find(".best-lifts-equipment");
            heading.TextContent.Trim().ShouldBe(DisplayNames.EquipmentType(isClassic: true));
            cut.FindAll(".equipment-switch").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void WhenPbHoldsOneRecord_EndToEndShowsRecordPillOnPage()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            new(
                IsClassic: true,
                IsSingleLift: false,
                Discipline: Discipline.Squat,
                Weight: 200.0m,
                WeightCategory: "93 kg",
                BodyWeight: 90.5m,
                MeetSlug: "test-meet",
                MeetType: Constants.Powerlifting,
                Date: new DateOnly(2024, 5, 10),
                Matches:
                [
                    new AthleteRecordMatch("Opinn flokkur", "93 kg", true, false, false),
                ],
                PreviousBest: null,
                TotalBreakdown: null),
        ];

        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement pill = cut.Find(".best-tile .esc-pill--record");
            pill.TextContent.Trim().ShouldBe("★ Íslandsmet");
            string tooltip = pill.GetAttribute("data-tooltip").ShouldNotBeNull();
            tooltip.ShouldBe("Opinn flokkur · 93 kg (kraftlyftingar)");
        });
    }

    [Fact]
    public void WhenOnlyEquippedBestsExist_KeptPageOpensOnEquippedWithoutNewHttpRequests()
    {
        // Arrange
        List<AthletePersonalBest> personalBests = [BuildBest(isClassic: false, weight: 250m, meetSlug: "equipped-meet")];
        RegisterHttpClient(personalBests: personalBests);
        BunitPersistentComponentState state = _context.AddPersistentState();
        IRenderedComponent<AthleteDetailsPage> prerendered = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        prerendered.WaitForAssertion(() => prerendered.Find(".best-tile-value"));
        state.TriggerOnPersisting();
        int requestsAfterPrerender = _handler.ShouldNotBeNull().RequestCount;

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.Find(".best-lifts-equipment").TextContent.Trim().ShouldBe(DisplayNames.EquipmentType(isClassic: false));
        cut.Find(".best-tile-value").GetAttribute("href").ShouldBe("/meets/equipped-meet");
        _handler.RequestCount.ShouldBe(requestsAfterPrerender);
    }

    [Fact]
    public void WhenSwitchingEquipment_RendersEquippedBestsWithoutNewHttpRequests()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet"),
            BuildBest(isClassic: false, weight: 250m, meetSlug: "equipped-meet"),
        ];
        RegisterHttpClient(personalBests: personalBests);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.FindAll(".equipment-switch button").Count.ShouldBe(2));
        int requestsAfterLoad = _handler.ShouldNotBeNull().RequestCount;

        // Act
        cut.FindAll(".equipment-switch button")[1].Click();

        // Assert
        cut.Find(".best-tile-value").GetAttribute("href").ShouldBe("/meets/equipped-meet");
        cut.FindAll(".equipment-switch button")[1].GetAttribute("aria-pressed").ShouldBe("true");
        _handler.RequestCount.ShouldBe(requestsAfterLoad);
    }

    [Fact]
    public void WhenSelectedEquipmentHasSingleLiftBests_RendersSeparateSingleLiftRow()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet"),
            BuildBest(isClassic: true, weight: 100m, meetSlug: "bench-meet", discipline: Discipline.Bench, isSingleLift: true),
        ];
        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".best-lift-tiles").Count.ShouldBe(2);
            cut.Find(".best-lift-tiles--single .esc-pill--single-lift").TextContent.Trim().ShouldBe(Constants.SingeLift);
        });
    }

    [Fact]
    public void WhenSingleLiftBestsOfTwoMeetTypesShareADate_RendersBothAfterRerender()
    {
        // Arrange
        AthletePersonalBest bench = BuildBest(isClassic: true, weight: 100m, meetSlug: "bench-meet", discipline: Discipline.Bench, isSingleLift: true);
        AthletePersonalBest pushPull = bench with { MeetSlug = "push-pull-meet", MeetType = Constants.PushPull };
        RegisterHttpClient(personalBests: [bench, pushPull]);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.FindAll(".best-lift-tiles--single .best-tile").Count.ShouldBe(2));

        // Act
        cut.Render(parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.FindAll(".best-lift-tiles--single .best-tile").Count.ShouldBe(2);
    }

    [Fact]
    public void WhenSelectedEquipmentHasOnlySingleLiftBests_OmitsFullPowerRow()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            BuildBest(isClassic: true, weight: 100m, meetSlug: "bench-meet", discipline: Discipline.Bench, isSingleLift: true),
        ];
        RegisterHttpClient(personalBests: personalBests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".best-lift-tiles").Count.ShouldBe(1);
            cut.FindAll(".best-lift-tiles--single").Count.ShouldBe(1);
        });
    }

    [Fact]
    public void WhenAthleteHasNoPersonalBests_BestSectionAndNavLinkAreAbsent()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h1").Count.ShouldBe(1));
        cut.FindAll("#bestaragangur").Count.ShouldBe(0);
        cut.FindAll("a.section-nav-link").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsLoadingStateInitially()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki keppanda...");
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();
        RegisterConfiguration();
        _context.AddAuthorization();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Keppandi fannst ekki."));
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenAthleteReturnsNull()
    {
        // Arrange
        RegisterNullAthleteHttpClient();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("Keppandi");
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsAthleteName_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Test Athlete");
        });
    }

    [Fact]
    public void RendersPhotoImg_InAthleteDetailHeader_WhenAthleteHasProfileImage()
    {
        // Arrange
        AthleteDetails athlete = AthleteDetailsPageMockHandler.AthleteWithPhoto("jondoe.jpg");
        RegisterHttpClient(athlete: athlete);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement img = cut.Find(".athlete-photo img");
            img.GetAttribute("src").ShouldStartWith($"{ImageBaseUrl}/jondoe.jpg");
        });
    }

    [Fact]
    public void RendersSvgPlaceholder_InAthleteDetailHeader_WhenAthleteHasNoProfileImage()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athlete-photo svg").ShouldNotBeNull();
            cut.FindAll(".athlete-photo img").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void WhenAthleteHasClubWithLogo_ClubPillLinksToClubWithSmallLogoAndFullName()
    {
        // Arrange
        AthleteDetails athlete = AthleteDetailsPageMockHandler.AthleteWithClubLogo("breidablik.png");
        RegisterHttpClient(athlete: athlete);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement pill = cut.Find(".club-pill");
            pill.TagName.ShouldBe("A");
            pill.GetAttribute("href").ShouldBe("/teams/test-club");
            pill.QuerySelector(".club-pill-name")!.TextContent.Trim().ShouldBe("Test Club");

            AngleSharp.Dom.IElement img = pill.QuerySelector("img").ShouldNotBeNull();
            string src = img.GetAttribute("src").ShouldNotBeNull();
            src.ShouldBe($"{ImageBaseUrl}/breidablik.png?width=64&height=64&crop=auto");
        });
    }

    [Fact]
    public void WhenAthleteHasClubWithNoLogo_ClubPillShowsMonogramAndFullName()
    {
        // Arrange
        AthleteDetails athlete = AthleteDetailsPageMockHandler.AthleteWithClubNoLogo();
        RegisterHttpClient(athlete: athlete);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement pill = cut.Find(".club-pill");
            pill.GetAttribute("href").ShouldBe("/teams/test-club");
            pill.QuerySelector(".club-pill-name")!.TextContent.Trim().ShouldBe("Test Club");

            AngleSharp.Dom.IElement fallback = pill.QuerySelector(".team-logo-fallback-text").ShouldNotBeNull();
            fallback.TextContent.Trim().ShouldBe("KSV");

            pill.QuerySelector("img").ShouldBeNull();
        });
    }

    [Fact]
    public void WhenAthleteHasClubButNoClubSlug_ClubPillShowsNameAsPlainText()
    {
        // Arrange
        AthleteDetails athlete = AthleteDetailsPageMockHandler.AthleteWithClubButNoSlug();
        RegisterHttpClient(athlete: athlete);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement pill = cut.Find(".club-pill");
            pill.TagName.ShouldNotBe("A");
            pill.QuerySelector("a").ShouldBeNull();
            pill.QuerySelector(".club-pill-name")!.TextContent.Trim().ShouldBe("Test Club");
        });
    }

    [Fact]
    public void WhenAthleteHasNoClub_ClubPillIsAbsent()
    {
        // Arrange
        AthleteDetails athlete = AthleteDetailsPageMockHandler.AthleteWithNoClub();
        RegisterHttpClient(athlete: athlete);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Test Athlete");
            cut.FindAll(".club-pill").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void AdminActionRow_IsAbsent_ForNonAdmin()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Test Athlete");
            cut.FindAll(".athlete-admin-row").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void AdminActionRow_SitsAboveHeroWithEditAndDelete_ForAdmin()
    {
        // Arrange
        RegisterHttpClient(isAdmin: true);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement row = cut.Find(".athlete-admin-row");
            row.QuerySelector("a[href='/athletes/test-athlete/edit']").ShouldNotBeNull();
            row.QuerySelector("button[aria-label='Eyða keppanda']").ShouldNotBeNull();
            AngleSharp.Dom.IElement? next = row.NextElementSibling;
            next.ShouldNotBeNull().ClassList.ShouldContain("hero");
        });
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    public void LoadAsync_StartsAllFiveRequestsBeforeDetailsResponds()
    {
        // Arrange
        ConcurrencyProbeHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        _context.AddAuthorization();

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldBe("Test Athlete"));
    }

    [Fact]
    public void WhenAthleteHasCurrentRecords_RendersPerEquipmentTableHeading()
    {
        // Arrange
        List<AthleteRecord> records =
        [
            new(
                Date: new DateOnly(2024, 3, 15),
                IsClassic: true,
                IsSingleLift: false,
                IsWithinPowerlifting: false,
                IsStandaloneDiscipline: false,
                WeightCategory: "83 kg",
                AgeCategory: "open",
                Type: Constants.Total,
                Weight: 600.0m,
                Meet: "Test Meet",
                MeetSlug: "test-meet"),
        ];

        RegisterHttpClient(records: records);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#islandsmet").TextContent.Trim().ShouldBe("Núverandi íslandsmet (1)");
            cut.Find(".records-tables h3").TextContent.Trim().ShouldBe("Klassískt");
            cut.Find(".records-tables .records-table-head .esc-pill").TextContent.Trim().ShouldBe("1 met");
        });
    }

    [Fact]
    public void WhenAthleteHasClassicAndEquippedRecords_RendersOneTablePerEquipmentClassicFirst()
    {
        // Arrange
        List<AthleteRecord> records =
        [
            BuildRecord(isClassic: false, type: Constants.Bench),
            BuildRecord(isClassic: true, type: Constants.Squat),
            BuildRecord(isClassic: false, type: Constants.Total),
        ];

        RegisterHttpClient(records: records);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#islandsmet").TextContent.Trim().ShouldBe("Núverandi íslandsmet (3)");
            List<string> regions = cut.FindAll(".records-tables [role=region]")
                .Select(r => r.GetAttribute("aria-label") ?? string.Empty)
                .ToList();
            regions.ShouldBe(["Íslandsmet – klassískt", "Íslandsmet – með búnaði"]);
            cut.FindAll(".records-tables table").Count.ShouldBe(2);
        });
    }

    [Fact]
    public void WhenRecordsSwitchEquipment_RecordsTablesStayIndependentOfSwitch()
    {
        // Arrange
        List<AthleteRecord> records =
        [
            BuildRecord(isClassic: true, type: Constants.Squat),
            BuildRecord(isClassic: false, type: Constants.Bench),
        ];
        List<AthletePersonalBest> bests =
        [
            BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet"),
            BuildBest(isClassic: false, weight: 250m, meetSlug: "equipped-meet"),
        ];

        RegisterHttpClient(records: records, personalBests: bests);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.FindAll(".equipment-switch button").Count.ShouldBe(2));

        // Act
        cut.FindAll(".equipment-switch button")[1].Click();

        // Assert
        cut.FindAll(".records-tables table").Count.ShouldBe(2);
    }

    [Fact]
    public void WhenAthleteHasNoRecords_RecordsSectionAndNavLinkAreAbsent()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet")];
        RegisterHttpClient(personalBests: bests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#bestaragangur").Count.ShouldBe(1));
        cut.FindAll("#islandsmet").Count.ShouldBe(0);
        cut.FindAll(".records-tables").Count.ShouldBe(0);
        cut.FindAll("a.section-nav-link").Select(a => a.TextContent.Trim()).ShouldNotContain("Íslandsmet");
    }

    [Fact]
    public void WhenAthleteHasParticipations_RendersCareerSectionNewestFirstWithNavLink()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Career.CareerTestData.Participation(meet: "Eldra mót", date: new DateOnly(2023, 3, 1)),
            Career.CareerTestData.Participation(meet: "Nýrra mót", date: new DateOnly(2025, 3, 1), isClassic: false),
        ];
        RegisterHttpClient(participations: participations);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#ferill").Count.ShouldBe(1));
        cut.FindAll("table tbody .career-meet-link").Select(a => a.TextContent).ShouldBe(["Nýrra mót", "Eldra mót"]);
        cut.FindAll("a.section-nav-link").Select(a => a.GetAttribute("href")).ShouldContain("/athletes/test-athlete#ferill");
    }

    [Fact]
    public void WhenEquipmentSwitches_CareerTabSelectionHeldByPageIsKept()
    {
        // Arrange
        List<AthletePersonalBest> personalBests =
        [
            BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet"),
            BuildBest(isClassic: false, weight: 250m, meetSlug: "equipped-meet"),
        ];
        List<AthleteParticipation> participations =
        [
            Career.CareerTestData.Participation(meet: "Klassískt mót", isClassic: true),
            Career.CareerTestData.Participation(meet: "Búnaðarmót", isClassic: false),
        ];
        RegisterHttpClient(personalBests: personalBests, participations: participations);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.FindAll(".career-tabs [role=tab]").Count.ShouldBe(3));
        cut.FindAll(".career-tabs [role=tab]")[2].Click();

        // Act
        cut.FindAll(".equipment-switch button")[1].Click();

        // Assert
        cut.FindAll(".career-tabs [role=tab]")[2].GetAttribute("aria-selected").ShouldBe("true");
        cut.FindAll("table tbody .career-meet-link").Select(a => a.TextContent).ShouldBe(["Búnaðarmót"]);
    }

    [Fact]
    public void WhenAthleteHasNoParticipations_CareerSectionAndNavLinkAreAbsent()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet")];
        RegisterHttpClient(personalBests: bests);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#bestaragangur").Count.ShouldBe(1));
        cut.FindAll("#ferill").Count.ShouldBe(0);
        cut.FindAll("a.section-nav-link").Select(a => a.TextContent.Trim()).ShouldNotContain("Ferill");
    }

    [Fact]
    public void WhenFewerThanTwoValidPowerliftingMeets_ProgressionSectionAndNavLinkAreAbsent()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Career.CareerTestData.Participation(meet: "Gilt mót", date: new DateOnly(2023, 3, 1)),
            Career.CareerTestData.Participation(meet: "Úr leik", date: new DateOnly(2024, 3, 1), isDisqualified: true),
            Career.CareerTestData.Participation(meet: "Bekkmót", date: new DateOnly(2025, 3, 1), meetType: Constants.Bench),
        ];
        RegisterHttpClient(participations: participations);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#ferill").Count.ShouldBe(1));
        cut.FindAll("#throun").Count.ShouldBe(0);
        cut.FindAll(".gain-cards").Count.ShouldBe(0);
        cut.FindAll("a.section-nav-link").Select(a => a.TextContent.Trim()).ShouldNotContain("Þróun");
    }

    [Fact]
    public void WhenTwoValidPowerliftingMeets_ProgressionSectionSitsBetweenBestAndRecordsInNav()
    {
        // Arrange
        List<AthletePersonalBest> bests = [BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet")];
        List<AthleteRecord> records = [BuildRecord(isClassic: true, Constants.Total)];
        List<AthleteParticipation> participations =
        [
            Career.CareerTestData.Participation(date: new DateOnly(2023, 3, 1)),
            Career.CareerTestData.Participation(date: new DateOnly(2024, 3, 1)),
        ];
        RegisterHttpClient(records: records, personalBests: bests, participations: participations);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2#throun").Count.ShouldBe(1));
        cut.FindAll(".gain-card").Count.ShouldBe(2);
        cut.FindAll("a.section-nav-link").Select(a => a.GetAttribute("href")).ShouldBe(
        [
            "/athletes/test-athlete#bestaragangur",
            "/athletes/test-athlete#throun",
            "/athletes/test-athlete#islandsmet",
            "/athletes/test-athlete#ferill",
        ]);
    }

    [Fact]
    public void WhenEquipmentSwitches_ProgressionSeriesFollowsAndHidesBelowTwoPoints()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet"),
            BuildBest(isClassic: false, weight: 250m, meetSlug: "equipped-meet"),
        ];
        List<AthleteParticipation> participations =
        [
            Career.CareerTestData.Participation(meet: "Klassískt 1", date: new DateOnly(2023, 3, 1)),
            Career.CareerTestData.Participation(meet: "Klassískt 2", date: new DateOnly(2024, 3, 1)),
            Career.CareerTestData.Participation(meet: "Búnaður 1", date: new DateOnly(2023, 9, 1), isClassic: false),
            Career.CareerTestData.Participation(meet: "Búnaður 2", date: new DateOnly(2024, 9, 1), isClassic: false),
            Career.CareerTestData.Participation(meet: "Búnaður 3", date: new DateOnly(2025, 9, 1), isClassic: false),
        ];
        RegisterHttpClient(personalBests: bests, participations: participations);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.FindAll(".chart-svg--wide .chart-pt").Count.ShouldBe(2));

        // Act
        cut.FindAll(".equipment-switch button")[1].Click();

        // Assert
        cut.FindAll(".chart-svg--wide .chart-pt .chart-tip-meet").Select(t => t.TextContent)
            .ShouldBe(["Búnaður 1", "Búnaður 2", "Búnaður 3"]);
    }

    [Fact]
    public void WhenSelectedEquipmentHasOnePowerliftingMeet_ProgressionSectionDisappearsOnSwitch()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet"),
            BuildBest(isClassic: false, weight: 250m, meetSlug: "equipped-meet"),
        ];
        List<AthleteParticipation> participations =
        [
            Career.CareerTestData.Participation(date: new DateOnly(2023, 3, 1)),
            Career.CareerTestData.Participation(date: new DateOnly(2024, 3, 1)),
            Career.CareerTestData.Participation(date: new DateOnly(2024, 9, 1), isClassic: false),
        ];
        RegisterHttpClient(personalBests: bests, participations: participations);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.FindAll("h2#throun").Count.ShouldBe(1));

        // Act
        cut.FindAll(".equipment-switch button")[1].Click();

        // Assert
        cut.FindAll("#throun").Count.ShouldBe(0);
        cut.FindAll("a.section-nav-link").Select(a => a.TextContent.Trim()).ShouldNotContain("Þróun");
    }

    [Fact]
    public void SeeInTable_SelectsThePowerliftingTabOfTheSelectedEquipment()
    {
        // Arrange
        List<AthletePersonalBest> bests =
        [
            BuildBest(isClassic: true, weight: 200m, meetSlug: "classic-meet"),
            BuildBest(isClassic: false, weight: 250m, meetSlug: "equipped-meet"),
        ];
        List<AthleteParticipation> participations =
        [
            Career.CareerTestData.Participation(meet: "Klassískt 1", date: new DateOnly(2023, 3, 1)),
            Career.CareerTestData.Participation(meet: "Klassískt 2", date: new DateOnly(2024, 3, 1)),
            Career.CareerTestData.Participation(meet: "Búnaður 1", date: new DateOnly(2023, 9, 1), isClassic: false),
            Career.CareerTestData.Participation(meet: "Búnaður 2", date: new DateOnly(2024, 9, 1), isClassic: false),
        ];
        RegisterHttpClient(personalBests: bests, participations: participations);
        IRenderedComponent<AthleteDetailsPage> cut = _context.Render<AthleteDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-athlete"));
        cut.WaitForAssertion(() => cut.FindAll(".chart-table-link").Count.ShouldBe(1));
        cut.FindAll(".equipment-switch button")[1].Click();

        // Act
        cut.Find(".chart-table-link").Click();

        // Assert
        cut.Find(".chart-table-link").GetAttribute("href").ShouldBe("/athletes/test-athlete#ferill");
        cut.Find(".career-tabs [role=tab][aria-selected=true]").TextContent.ShouldContain("Kraftlyftingar með búnaði");
        cut.FindAll("table tbody .career-meet-link").Select(a => a.TextContent).ShouldBe(["Búnaður 2", "Búnaður 1"]);
    }

    public void Dispose()
    {
        _handler?.Dispose();
        _slugSwitchHandler?.Dispose();
        _context.Dispose();
    }

    private static AthleteRecord BuildRecord(bool isClassic, string type) =>
        new(
            Date: new DateOnly(2024, 3, 15),
            IsClassic: isClassic,
            IsSingleLift: false,
            IsWithinPowerlifting: false,
            IsStandaloneDiscipline: false,
            WeightCategory: "83 kg",
            AgeCategory: "Opinn flokkur",
            Type: type,
            Weight: 200.0m,
            Meet: "Test Meet",
            MeetSlug: "test-meet");

    private static AthletePersonalBest BuildBest(
        bool isClassic,
        decimal weight,
        string meetSlug,
        Discipline discipline = Discipline.Squat,
        bool isSingleLift = false) =>
        new(
            IsClassic: isClassic,
            IsSingleLift: isSingleLift,
            Discipline: discipline,
            Weight: weight,
            WeightCategory: "83 kg",
            BodyWeight: 80.0m,
            MeetSlug: meetSlug,
            MeetType: Constants.Powerlifting,
            Date: new DateOnly(2024, 5, 10),
            Matches: [],
            PreviousBest: null,
            TotalBreakdown: null);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(
        List<AthleteRecord>? records = null,
        List<AthletePersonalBest>? personalBests = null,
        List<AthleteParticipation>? participations = null,
        bool delay = false,
        AthleteDetails? athlete = null,
        bool isAdmin = false,
        List<AthleteClubHistoryEntry>? clubHistory = null,
        List<AthleteClubHistoryEntryDetails>? adminClubHistory = null,
        List<ClubOption>? clubOptions = null,
        AthleteDetails? athleteAfterClubHistoryChange = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        AthleteDetailsPageMockHandler handler = new(
            records ?? [],
            personalBests ?? [],
            participations ?? [],
            delay,
            athlete,
            clubHistory,
            adminClubHistory,
            clubOptions,
            athleteAfterClubHistoryChange);
        _handler = handler;

        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (isAdmin)
        {
            authorization.SetAuthorized("admin").SetRoles("Admin");
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterSlugSwitchClient(string? holdSlug = null, string[]? equippedOnlySlugs = null)
    {
        SlugSwitchHandler handler = new(holdSlug, equippedOnlySlugs ?? []);
        _slugSwitchHandler = handler;
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        _context.AddAuthorization();
    }

    private void RegisterConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = ImageBaseUrl,
            })
            .Build();
        _context.Services.AddSingleton(configuration);
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddScoped<WaitingRequestsState>();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullAthleteHttpClient()
    {
        NullAthleteHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingAthleteHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        RegisterConfiguration();
        _context.AddAuthorization();
    }

    private sealed class NullAthleteHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }

    // Holds the details response until the four list requests have arrived, so a
    // loader that awaits details before starting the others never completes.
    private sealed class ConcurrencyProbeHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource _listsRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _listRequestCount;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;
            bool isListRequest = path.EndsWith("/records", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/personalbests", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/participations", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/clubhistory", StringComparison.OrdinalIgnoreCase);

            if (isListRequest)
            {
                if (Interlocked.Increment(ref _listRequestCount) == 4)
                {
                    _listsRequested.SetResult();
                }

                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json"),
                };
            }

            await _listsRequested.Task.WaitAsync(cancellationToken);

            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = System.Net.Http.Json.JsonContent.Create(
                    new AthleteDetails("test-athlete", "Test Athlete", 1990, null, null, null, null, null, null, null)),
            };
        }
    }

    private sealed class FailingAthleteHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("Server error");
        }
    }

    private sealed class SlugSwitchHandler(string? holdSlug, string[] equippedOnlySlugs) : HttpMessageHandler
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> _requestedPaths = [];

        internal IReadOnlyList<string> RequestedPaths
        {
            get
            {
                lock (_requestedPaths)
                {
                    return [.. _requestedPaths];
                }
            }
        }

        internal void Release() => _release.SetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;
            lock (_requestedPaths)
            {
                _requestedPaths.Add(path);
            }

            string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string slug = parts[1];

            if (slug == holdSlug)
            {
                await _release.Task.WaitAsync(cancellationToken);
            }

            bool equippedOnly = equippedOnlySlugs.Contains(slug);
            List<AthletePersonalBest> bests = equippedOnly
                ? [BuildBest(isClassic: false, weight: 250m, meetSlug: "meet-1")]
                : [BuildBest(isClassic: true, weight: 200m, meetSlug: "meet-1"), BuildBest(isClassic: false, weight: 250m, meetSlug: "meet-1")];

            AthleteParticipation powerlifting = BuildParticipation(Constants.Powerlifting, "meet-1");
            AthleteParticipation bench = BuildParticipation(Constants.Bench, "meet-2");

            object body = parts.Length == 2
                ? new AthleteDetails(slug, slug, 1990, null, null, null, null, null, "Opinn flokkur", "-83")
                : parts[2] switch
                {
                    "personalbests" => bests,
                    "participations" => new List<AthleteParticipation> { powerlifting, bench },
                    _ => Array.Empty<AthleteRecord>(),
                };

            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = System.Net.Http.Json.JsonContent.Create(body, body.GetType()),
            };
        }

        private static AthleteParticipation BuildParticipation(string meetType, string meetSlug) =>
            new(
                new DateOnly(2024, 5, 10),
                "Meet " + meetSlug,
                meetSlug,
                meetType,
                null,
                null,
                1,
                "83 kg",
                "Opinn flokkur",
                80m,
                200m,
                150m,
                250m,
                600m,
                0m,
                null,
                false,
                true,
                []);
    }
}
