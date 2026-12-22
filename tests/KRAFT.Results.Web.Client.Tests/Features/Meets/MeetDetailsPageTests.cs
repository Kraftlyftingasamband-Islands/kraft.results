using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetDetailsPageTests : IDisposable
{
    private const string SectionHeadings = "h2:not(.confirm-dialog-title)";

    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki mót...");
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenMeetReturnsNull()
    {
        // Arrange
        RegisterNullMeetHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("Mót");
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsMeetTitle_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Test Meet");
        });
    }

    [Fact]
    public void HidesWinnersAndViewSwitch_WhenNoIpfPointsPresent()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(ipfPoints: 0m, pointsRank: 1)];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#urslit").ShouldNotBeNull());
        cut.FindAll(".meet-winner").Count.ShouldBe(0);
        cut.FindAll(".results-view-switch").Count.ShouldBe(0);
    }

    [Fact]
    public void HidesWinnersAndViewSwitch_WhenMeetDoesNotCalculatePlaces()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(ipfPoints: 450.5m, pointsRank: 1)];
        RegisterHttpClient(participations: participations, calculatePlaces: false);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#urslit").ShouldNotBeNull());
        cut.FindAll(".meet-winner").Count.ShouldBe(0);
        cut.FindAll(".results-view-switch").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsWinnersAndViewSwitch_WhenCalculatePlacesAndIpfPointsPresent()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(ipfPoints: 450.5m, pointsRank: 1)];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-winner").ShouldNotBeNull());
        cut.FindAll(".results-view-switch button").Select(b => b.TextContent.Trim()).ShouldBe(["Flokkar", "Stig"]);
    }

    [Fact]
    public void ShowsPointsRankOneOfEachGenderAsWinner_WomenFirst()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(participationId: 1, athlete: "Jón Jónsson", athleteSlug: "jon-jonsson", gender: "Karlar", ipfPoints: 80.25m, pointsRank: 1),
            MakeParticipation(participationId: 2, athlete: "Páll Pálsson", athleteSlug: "pall-palsson", gender: "Karlar", ipfPoints: 90m, pointsRank: 2),
            MakeParticipation(participationId: 3, athlete: "Anna Önnudóttir", athleteSlug: "anna-onnudottir", gender: "Konur", ipfPoints: 70.5m, pointsRank: 1),
        ];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-winner").Count.ShouldBe(2));
        IReadOnlyList<IElement> winners = cut.FindAll(".meet-winner");
        winners[0].QuerySelector(".meet-winner-label")!.TextContent.ShouldBe("Stigahæst");
        winners[0].QuerySelector("a")!.GetAttribute("href").ShouldBe("/athletes/anna-onnudottir");
        winners[0].QuerySelector(".meet-winner-points")!.TextContent.ShouldBe("70,50");
        winners[1].QuerySelector(".meet-winner-label")!.TextContent.ShouldBe("Stigahæstur");
        winners[1].QuerySelector("a")!.TextContent.ShouldBe("Jón Jónsson");
        winners[1].QuerySelector(".meet-winner-points")!.TextContent.ShouldBe("80,25");
    }

    [Fact]
    public void ShowsOneWinner_WhenMeetHasOneGender()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(participationId: 1, gender: "Karlar", ipfPoints: 80m, pointsRank: 1),
            MakeParticipation(participationId: 2, athleteSlug: "pall-palsson", gender: "Karlar", ipfPoints: 70m, pointsRank: 2),
        ];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-winner").Count.ShouldBe(1));
        cut.Find(".meet-winner-label").TextContent.ShouldBe("Stigahæstur");
    }

    [Fact]
    public void ShowsMeetFacts_InHeaderCard()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(participationId: 1),
            MakeParticipation(participationId: 2, athleteSlug: "pall-palsson"),
        ];
        RegisterHttpClient(participations: participations);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header h1").TextContent.ShouldBe("Test Meet"));
        cut.Find(".meet-header-where").TextContent.ShouldBe("15.03.2024, Reykjavík");
        cut.FindAll(".meet-header-tags .meet-tag").Select(t => t.TextContent.Trim())
            .ShouldBe(["Powerlifting", "Klassískt", "2 keppendur"]);
    }

    [Fact]
    public void ShowsEquippedTag_WhenMeetIsNotClassic()
    {
        // Arrange
        RegisterHttpClient(isClassic: false);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-tag--equipped").TextContent.Trim().ShouldBe("Með búnaði"));
        cut.FindAll(".meet-tag--classic").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsAdminButtonsInHeaderCard_WhenAdmin()
    {
        // Arrange
        RegisterHttpClient(isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-header .admin-actions .btn-action").Count.ShouldBe(3));
    }

    [Fact]
    public void HidesAdminButtons_WhenVisitor()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header").ShouldNotBeNull());
        cut.FindAll(".admin-actions").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsClassView_WhenViewIsUnset()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-view-switch button[aria-pressed='true']").TextContent.Trim().ShouldBe("Flokkar"));
        cut.FindAll(".points-results").Count.ShouldBe(0);
        cut.FindAll(".results-table .class-cell").Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ShowsClassView_WhenViewIsUnknown()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "something");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-view-switch button[aria-pressed='true']").TextContent.Trim().ShouldBe("Flokkar"));
        cut.FindAll(".points-results").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsPointsView_WhenViewIsPoints()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-view-switch button[aria-pressed='true']").TextContent.Trim().ShouldBe("Stig"));
        cut.FindAll(".points-results h3").Select(h => h.TextContent).ShouldBe(["Konur", "Karlar"]);
        cut.FindAll(".results-table .class-cell").Count.ShouldBe(0);
    }

    [Fact]
    public void PointsView_ListsOnlyRankedLiftersInPointsRankOrder()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".points-results").ShouldNotBeNull());
        IElement men = cut.FindAll(".points-results .results-group")[1];
        men.QuerySelectorAll(".results-table .result-name").Select(a => a.TextContent)
            .ShouldBe(["Jón Jónsson", "Páll Pálsson"]);
        men.QuerySelectorAll(".results-table .col-rank .medal-badge").Select(m => m.TextContent)
            .ShouldBe(["1", "2"]);
    }

    [Fact]
    public void PointsView_ShowsAgeCategoryAndWeightClassUnderName()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".points-results").ShouldNotBeNull());
        cut.Find(".points-results .results-table .result-meta").TextContent.ShouldBe("Opinn flokkur · 63 kg");
    }

    [Fact]
    public void ChoosingPoints_StoresViewInAddress()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true);
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".results-view-switch").ShouldNotBeNull());

        // Act
        cut.FindAll(".results-view-switch button")[1].Click();

        // Assert
        _context.Services.GetRequiredService<NavigationManager>().Uri.ShouldBe("http://localhost/meets/test-meet?view=points");
    }

    [Fact]
    public void ChoosingClasses_RemovesViewFromAddress()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true);
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");
        cut.WaitForAssertion(() => cut.Find(".results-view-switch").ShouldNotBeNull());

        // Act
        cut.FindAll(".results-view-switch button")[0].Click();

        // Assert
        _context.Services.GetRequiredService<NavigationManager>().Uri.ShouldBe("http://localhost/meets/test-meet");
    }

    [Fact]
    public void SectionLinks_KeepQueryString()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet(), calculatePlaces: true, teamPoints: MakeTeamPoints());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".section-nav").ShouldNotBeNull());
        cut.FindAll(".section-nav-link").Select(a => a.GetAttribute("href"))
            .ShouldBe(["/meets/test-meet?view=points#urslit", "/meets/test-meet?view=points#lidakeppni"]);
    }

    [Fact]
    public void ShowsPhotoCountLink_WhenPhotoCountIsGreaterThanZero()
    {
        // Arrange
        RegisterHttpClient(photoCount: 42);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement link = cut.Find(".photo-count-link");
            link.TextContent.ShouldContain("42 myndir");
            link.GetAttribute("href").ShouldBe("/meets/test-meet/gallery");
        });
    }

    [Fact]
    public void HidesPhotoCountLink_WhenPhotoCountIsZero()
    {
        // Arrange
        RegisterHttpClient(photoCount: 0);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".photo-count-link").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void ShowsSingleDate_WhenEndDateIsNull()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            string paragraphText = cut.Find("p").TextContent;
            paragraphText.ShouldContain("15.03.2024");
            paragraphText.ShouldNotContain(" - ");
        });
    }

    [Fact]
    public void ShowsDateRange_WhenEndDateIsDifferentFromStartDate()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2024, 3, 15),
            endDate: new DateOnly(2024, 3, 16));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            string paragraphText = cut.Find("p").TextContent;
            paragraphText.ShouldContain("15.03.2024 - 16.03.2024");
        });
    }

    [Fact]
    public void ShowsResultsEntryLinkToEntryPage_WhenAdmin()
    {
        // Arrange
        RegisterHttpClient();
        _context.AddAuthorization().SetRoles("Admin");

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement link = cut.Find(".admin-actions a[aria-label='Skrá úrslit']");
            link.TextContent.Trim().ShouldBe("Skrá úrslit");
            link.GetAttribute("href").ShouldBe("/meets/test-meet/results");
        });
    }

    [Fact]
    public void RendersNoResultEntryControls_WhenAdmin()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)]),
        ];
        RegisterHttpClient(participations: participations);
        _context.AddAuthorization().SetRoles("Admin");

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".results-table").ShouldNotBeNull();
            cut.FindAll(".add-participant-form").Count.ShouldBe(0);
            cut.FindAll("button.btn-edit-weight").Count.ShouldBe(0);
            cut.FindAll("button.btn-remove-participant").Count.ShouldBe(0);
            cut.FindAll("button.pill-clickable").Count.ShouldBe(0);
            cut.FindAll("input.inline-attempt-input").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void ShowsMeetDateMessage_WhenUpcomingMeetHasNoParticipants()
    {
        // Arrange
        RegisterHttpClient(startDate: new DateOnly(2027, 1, 23), isUpcoming: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim().ShouldBe("Mótið fer fram 23.01.2027."));
        cut.FindAll(SectionHeadings).Count.ShouldBe(0);
        cut.FindAll(".section-nav").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsRegisteredAthletesWithoutResults_WhenUpcomingMeetHasParticipants()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(ipfPoints: 450.5m, attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)]),
        ];
        RegisterHttpClient(participations: participations, calculatePlaces: true, isUpcoming: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir").TextContent.ShouldBe("Skráðir keppendur"));
        cut.FindAll(SectionHeadings).Count.ShouldBe(1);
        IElement navLink = cut.Find(".section-nav-link");
        cut.FindAll(".section-nav-link").Count.ShouldBe(1);
        navLink.GetAttribute("href").ShouldBe("/meets/test-meet#skradir");
        cut.Find(".registration-name").GetAttribute("href").ShouldBe("/athletes/jon-jonsson");
        cut.FindAll(".results-table").Count.ShouldBe(0);
        cut.FindAll(".meet-message").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsUnpublishedMessageAndNoResultData_WhenPastUnpublishedMeetAndVisitor()
    {
        // Arrange
        RegisterHttpClient(
            publishedResults: false,
            records: [MakeRecord()],
            teamPoints: MakeTeamPoints());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim().ShouldBe("Úrslit hafa ekki verið birt."));
        cut.FindAll(SectionHeadings).Count.ShouldBe(0);
        cut.FindAll(".section-nav").Count.ShouldBe(0);
        cut.FindAll(".unpublished-notice").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsMeetDateMessage_WhenUpcomingUnpublishedMeetAndVisitor()
    {
        // Arrange
        RegisterHttpClient(startDate: new DateOnly(2027, 1, 23), isUpcoming: true, publishedResults: false);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim().ShouldBe("Mótið fer fram 23.01.2027."));
    }

    [Fact]
    public void ShowsNoResultsMessage_WhenPastMeetHasNoParticipants()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim().ShouldBe("Engin úrslit hafa verið skráð."));
        cut.FindAll(SectionHeadings).Count.ShouldBe(0);
        cut.FindAll(".section-nav").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsResultsWithNotice_WhenAdminAndMeetIsUnpublished()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)]),
        ];
        RegisterHttpClient(
            participations: participations,
            publishedResults: false,
            records: [MakeRecord()],
            teamPoints: MakeTeamPoints(),
            isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice").TextContent.Trim().ShouldBe("Úrslit eru ekki birt. Aðeins stjórnendur sjá þau."));
        cut.Find("h2#urslit").ShouldNotBeNull();
        cut.Find("h2#lidakeppni").ShouldNotBeNull();
        cut.Find("#met").ShouldNotBeNull();
        cut.Find(".results-table").ShouldNotBeNull();
        cut.FindAll(".meet-message").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoticeAndNoResultsMessage_WhenAdminAndUnpublishedMeetHasNoParticipants()
    {
        // Arrange
        RegisterHttpClient(publishedResults: false, isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice").ShouldNotBeNull());
        cut.Find(".meet-message").TextContent.Trim().ShouldBe("Engin úrslit hafa verið skráð.");
        cut.FindAll(SectionHeadings).Count.ShouldBe(0);
        cut.FindAll(".section-nav").Count.ShouldBe(0);
    }

    [Fact]
    public void HidesNotice_WhenAdminAndMeetIsPublished()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation()];
        RegisterHttpClient(participations: participations, isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#urslit").ShouldNotBeNull());
        cut.FindAll(".unpublished-notice").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // Óli is disqualified and Sigga has total 0, so the API gives neither a points rank.
    private static List<MeetParticipation> PointsMeet() =>
    [
        MakeParticipation(participationId: 1, athlete: "Páll Pálsson", athleteSlug: "pall-palsson", gender: "Karlar", weightCategory: "93", ipfPoints: 70m, pointsRank: 2),
        MakeParticipation(participationId: 2, athlete: "Jón Jónsson", athleteSlug: "jon-jonsson", gender: "Karlar", ipfPoints: 80m, pointsRank: 1),
        MakeParticipation(participationId: 3, athlete: "Óli Ólason", athleteSlug: "oli-olason", gender: "Karlar", ipfPoints: 0m, pointsRank: null, disqualified: true),
        MakeParticipation(participationId: 4, athlete: "Anna Önnudóttir", athleteSlug: "anna-onnudottir", gender: "Konur", weightCategory: "63", ipfPoints: 60m, pointsRank: 1),
        MakeParticipation(participationId: 5, athlete: "Sigga Sig", athleteSlug: "sigga-sig", gender: "Konur", weightCategory: "63", ipfPoints: 0m, pointsRank: null, total: 0m),
    ];

    private static MeetParticipation MakeParticipation(
        decimal ipfPoints = 0m,
        IEnumerable<MeetAttempt>? attempts = null,
        int participationId = 1,
        string athlete = "Jón Jónsson",
        string athleteSlug = "jon-jonsson",
        string gender = "M",
        string weightCategory = "83",
        int? pointsRank = null,
        bool disqualified = false,
        decimal total = 600m) =>
        new(
            ParticipationId: participationId,
            MeetId: 1,
            Rank: 1,
            Athlete: athlete,
            AthleteSlug: athleteSlug,
            Gender: gender,
            YearOfBirth: 1990,
            AgeCategory: "Opinn flokkur",
            AgeCategorySlug: "open",
            WeightCategory: weightCategory,
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            BodyWeight: 82.5m,
            Total: total,
            IpfPoints: ipfPoints,
            Disqualified: disqualified,
            Attempts: attempts ?? [])
        {
            PointsRank = pointsRank,
        };

    private static MeetRecordEntry MakeRecord() =>
        new("Jón Jónsson", "jon-jonsson", "Hnébeygja", "83", "Opinn flokkur", 200m, true);

    private static MeetTeamPointsResponse MakeTeamPoints() =>
        new(true, [], [new TeamCompetitionStanding(1, "Ármann", "ÁRM", "armann", null, 12)], []);

    private IRenderedComponent<MeetDetailsPage> RenderPage(string? view = null)
    {
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(navigation.GetUriWithQueryParameters(
            "/meets/test-meet",
            new Dictionary<string, object?> { ["view"] = view }));

        return _context.Render<MeetDetailsPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(
        List<MeetParticipation>? participations = null,
        bool calculatePlaces = false,
        bool delay = false,
        int photoCount = 0,
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        bool publishedResults = true,
        bool isUpcoming = false,
        List<MeetRecordEntry>? records = null,
        MeetTeamPointsResponse? teamPoints = null,
        bool isAdmin = false,
        bool isClassic = true)
    {
        MeetDetailsPageMockHandler handler = new(
            participations ?? [],
            calculatePlaces,
            delay,
            photoCount,
            startDate,
            endDate,
            publishedResults,
            isUpcoming,
            records,
            teamPoints,
            isClassic);

        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (isAdmin)
        {
            authorization.SetAuthorized("admin").SetRoles("Admin");
        }

        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullMeetHttpClient()
    {
        NullMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private sealed class NullMeetHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class FailingMeetHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("Server error");
        }
    }
}
