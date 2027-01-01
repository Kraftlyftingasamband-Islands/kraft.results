using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.TeamCompetition;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetDetailsPageTests : IDisposable
{
    private const string OpenAndAgeClasses = "AgeCategoriesAndOpen";
    private const string SectionHeadings = "h2:not(.confirm-dialog-title)";

    private static readonly ParticipationCountry Norway = new("NOR", "NO", "Noregur");

    private readonly BunitContext _context = new();
    private MeetSwitchHandler? _meetSwitchHandler;
    private PublishingHandler? _publishingHandler;

    [Fact]
    public void ShowsNewMeetWithParticipations_WhenSlugChanges()
    {
        // Arrange
        RegisterMeetSwitchClient();
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "meet-a"));
        cut.WaitForAssertion(() => cut.Find("#meet-title").TextContent.ShouldBe("meet-a"));

        // Act
        cut.Render(parameters => parameters.Add(p => p.Slug, "meet-b"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#meet-title").TextContent.ShouldBe("meet-b");
            TableNames(cut).ShouldBe(["Athlete of meet-b"]);
        });
        _meetSwitchHandler!.RequestedPaths.ShouldContain("/meets/meet-b");
        _meetSwitchHandler.RequestedPaths.ShouldContain("/meets/meet-b/participations");
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    public void ShowsClubRegistrationBar_ToClubAdmin()
    {
        // Arrange
        ClubAdminHandler handler = new(new MeetDetailsPageMockHandler(
            [],
            startDate: new DateOnly(2027, 2, 6),
            isUpcoming: true,
            registrationOpensOn: new DateOnly(2027, 1, 6)));
        _context.Services.AddSingleton(new HttpClient(handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _context.Services.AddScoped<MyAthleteState>();
        RegisterLiveMeetFeed();
        _context.AddAuthorization().SetAuthorized("anna");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".club-registration-bar .claim-row-title").TextContent.ShouldBe("Stjarnan: 1 skráður"));
        cut.Find(".club-registration-bar .claim-row-meta").TextContent.ShouldBe("Skráningu lýkur 16.01.2027");
    }

    [Fact]
    public void DoesNotRequestMeetAgain_WhenOnlyQueryParametersChange()
    {
        // Arrange
        RegisterMeetSwitchClient();
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "meet-a"));
        cut.WaitForAssertion(() => cut.Find("#meet-title").TextContent.ShouldBe("meet-a"));
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        navigation.NavigateTo(navigation.GetUriWithQueryParameters(
            "/meets/meet-a",
            new Dictionary<string, object?> { ["view"] = "points", ["gender"] = "M", ["ageCategory"] = "open", ["records"] = "1" }));
        cut.Render(parameters => parameters.Add(p => p.Slug, "meet-a"));

        // Assert
        cut.Find("#meet-title").TextContent.ShouldBe("meet-a");
        _meetSwitchHandler!.RequestedPaths.Count(x => x == "/meets/meet-a").ShouldBe(1);
    }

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
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();
        _context.Services.AddScoped<MyAthleteState>();
        RegisterLiveMeetFeed();
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Mót fannst ekki."));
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
    public void SetsBrowserTabTitle_ToTheMeetTitle()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            RenderFragment title = cut.FindComponent<PageTitle>().Instance.ChildContent!;
            WebUtility.HtmlDecode(_context.Render(title).Markup).ShouldBe("Test Meet");
        });
    }

    [Fact]
    public void SetsBrowserTabTitle_ToTheMeetTitle_WhenUnpublished()
    {
        // Arrange
        RegisterHttpClient(publishedResults: false);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            p => p.Add(c => c.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            RenderFragment title = cut.FindComponent<PageTitle>().Instance.ChildContent!;
            WebUtility.HtmlDecode(_context.Render(title).Markup).ShouldBe("Test Meet");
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
    public void ShowsOnlyTheDeleteButtonInHeaderCard_WhenAdmin()
    {
        // Arrange
        RegisterHttpClient(isAdmin: true, management: new MeetManagement(true, true, true, [], true, true));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-header .admin-actions .btn-action").ShouldHaveSingleItem().GetAttribute("aria-label").ShouldBe("Eyða móti"));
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
    public void FilterBar_OffersEveryoneWomenAndMen_WhenMeetHasBothGenders()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-gender").ShouldNotBeNull());
        cut.FindAll(".filter-gender button").Select(b => b.TextContent.Trim()).ShouldBe(["Allir", "Konur", "Karlar"]);
        cut.Find(".filter-gender button[aria-pressed='true']").TextContent.Trim().ShouldBe("Allir");
    }

    [Fact]
    public void FilterBar_HidesGenderAndAgeChoices_WhenMeetHasOneOfEach()
    {
        // Arrange
        RegisterHttpClient(participations: [MakeParticipation(gender: "Karlar")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#urslit").ShouldNotBeNull());
        cut.FindAll(".filter-gender").Count.ShouldBe(0);
        cut.FindAll(".filter-age").Count.ShouldBe(0);
    }

    [Fact]
    public void FilterBar_OffersAllAgeCategoriesFirst_ThenTheMeetsCategoriesInClassOrder()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-age").ShouldNotBeNull());
        cut.FindAll(".filter-age button").Select(b => b.TextContent.Trim())
            .ShouldBe(["Allir aldursflokkar", "Unglingaflokkur", "Opinn flokkur", "Öldungaflokkur 1"]);
    }

    [Fact]
    public void GenderInAddress_ShowsOnlyThatGender()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "f");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-gender button[aria-pressed='true']").TextContent.Trim().ShouldBe("Konur"));
        TableNames(cut).ShouldBe(["Anna Önnudóttir", "Bára Báru"]);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("M")]
    public void UnknownGenderInAddress_IsTreatedAsUnset(string gender)
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: gender);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-gender button[aria-pressed='true']").TextContent.Trim().ShouldBe("Allir"));
        TableNames(cut).Count.ShouldBe(6);
    }

    [Fact]
    public void GenderTheMeetLacks_IsTreatedAsUnset()
    {
        // Arrange
        RegisterHttpClient(participations: [MakeParticipation(gender: "Karlar")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "f");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.Trim().ShouldBe("1 keppandi"));
        TableNames(cut).ShouldBe(["Jón Jónsson"]);
    }

    [Fact]
    public void AgeCategoryInAddress_ShowsOnlyThatAgeCategory()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(ageCategory: "masters1");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-age button[aria-pressed='true']").TextContent.Trim().ShouldBe("Öldungaflokkur 1"));
        TableNames(cut).ShouldBe(["Bára Báru", "Einar Einarsson", "Gunnar Gunnarsson"]);
    }

    [Theory]
    [InlineData("masters4")]
    [InlineData("nonsense")]
    public void AgeCategoryTheMeetLacks_IsTreatedAsUnset(string ageCategory)
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(ageCategory: ageCategory);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-age button[aria-pressed='true']").TextContent.Trim().ShouldBe("Allir aldursflokkar"));
        TableNames(cut).Count.ShouldBe(6);
    }

    [Fact]
    public void RecordsButton_CountsLiftersWithARecord_WhateverTheOtherFilters()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "f", ageCategory: "open");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-records").TextContent.Trim().ShouldBe("Met (3)"));
        cut.Find(".filter-records").GetAttribute("aria-pressed").ShouldBe("false");
    }

    [Fact]
    public void RecordsButton_IsHidden_WhenNoLifterHasARecord()
    {
        // Arrange
        RegisterHttpClient(participations: PointsMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#urslit").ShouldNotBeNull());
        cut.FindAll(".filter-records").Count.ShouldBe(0);
    }

    [Fact]
    public void RecordsInAddress_ShowsExactlyTheLiftersWithARecord_DisqualifiedIncluded()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(records: "true");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-records").GetAttribute("aria-pressed").ShouldBe("true"));
        TableNames(cut).ShouldBe(["Anna Önnudóttir", "Einar Einarsson", "Gunnar Gunnarsson"]);
    }

    [Fact]
    public void RecordsValueOtherThanTrue_IsTreatedAsUnset()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(records: "yes");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-records").GetAttribute("aria-pressed").ShouldBe("false"));
        TableNames(cut).Count.ShouldBe(6);
    }

    [Fact]
    public void Filters_Combine()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "m", ageCategory: "masters1", records: "true");

        // Assert
        cut.WaitForAssertion(() => TableNames(cut).ShouldBe(["Einar Einarsson", "Gunnar Gunnarsson"]));
    }

    [Fact]
    public void PointsView_FilteredList_KeepsWholeMeetRank()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet(), calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points", gender: "m", ageCategory: "masters1");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".points-results").ShouldNotBeNull());
        TableNames(cut).ShouldBe(["Einar Einarsson"]);
        cut.FindAll(".points-results .results-table .col-rank .medal-badge").Select(m => m.TextContent).ShouldBe(["2"]);
    }

    [Fact]
    public void Status_CountsEveryLifter_WhenNothingIsFiltered()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.Trim().ShouldBe("6 keppendur"));
        cut.Find(".results-count").GetAttribute("role").ShouldBe("status");
    }

    [Fact]
    public void Status_CountsShownOfAllLifters_WhenFiltered()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "f");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.Trim().ShouldBe("2 af 6 keppendum"));
    }

    [Fact]
    public void Status_CountsOnlyRankedLifters_InPointsView()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet(), calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.Trim().ShouldBe("5 af 6 keppendum"));
    }

    [Fact]
    public void OpenAndAgeClasses_ListsEveryoneInOpenClass_AndJuniorsAgainInTheirClass()
    {
        // Arrange
        RegisterHttpClient(participations: OpenAndAgeClassesMeet(), resultMode: OpenAndAgeClasses);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.FindAll(".results-group h3").Select(h => h.TextContent).ShouldBe(["Karlar — Opinn flokkur", "Karlar — Unglingaflokkur"]);
        TableNames(cut).ShouldBe(["Bjarni Opni", "Ásgeir Miðjuson", "Gunnar Ungi", "Gunnar Ungi"]);
    }

    [Fact]
    public void OpenAndAgeClasses_FilterBar_OffersOpenClass_WhenNobodyIsRegisteredAsOpen()
    {
        // Arrange
        RegisterHttpClient(
            participations: [MakeParticipation(athlete: "Gunnar Ungi", ageCategory: "Unglingaflokkur", ageCategorySlug: "junior", ageCategoryPlace: 1)],
            resultMode: OpenAndAgeClasses);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-age").ShouldNotBeNull());
        cut.FindAll(".filter-age button").Select(b => b.TextContent.Trim())
            .ShouldBe(["Allir aldursflokkar", "Unglingaflokkur", "Opinn flokkur"]);
    }

    [Fact]
    public void OpenAndAgeClasses_OpenClassInAddress_ShowsOnlyTheOpenClassWithEveryone()
    {
        // Arrange
        RegisterHttpClient(participations: OpenAndAgeClassesMeet(), resultMode: OpenAndAgeClasses);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(ageCategory: "open");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-age button[aria-pressed='true']").TextContent.Trim().ShouldBe("Opinn flokkur"));
        cut.FindAll(".results-group h3").Select(h => h.TextContent).ShouldBe(["Karlar — Opinn flokkur"]);
        TableNames(cut).ShouldBe(["Bjarni Opni", "Ásgeir Miðjuson", "Gunnar Ungi"]);
        cut.Find(".results-count").TextContent.Trim().ShouldBe("3 keppendur");
    }

    [Fact]
    public void OpenAndAgeClasses_AgeClassInAddress_ShowsOnlyThatClassWithItsOwnPlaces()
    {
        // Arrange
        RegisterHttpClient(participations: OpenAndAgeClassesMeet(), resultMode: OpenAndAgeClasses);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(ageCategory: "junior");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".filter-age button[aria-pressed='true']").TextContent.Trim().ShouldBe("Unglingaflokkur"));
        cut.FindAll(".results-group h3").Select(h => h.TextContent).ShouldBe(["Karlar — Unglingaflokkur"]);
        TableNames(cut).ShouldBe(["Gunnar Ungi"]);
        cut.Find(".results-table .col-rank .medal-badge").TextContent.ShouldBe("1");
    }

    [Fact]
    public void OpenAndAgeClasses_Status_CountsEachLifterOnce()
    {
        // Arrange
        RegisterHttpClient(participations: OpenAndAgeClassesMeet(), resultMode: OpenAndAgeClasses);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.Trim().ShouldBe("3 keppendur"));
    }

    [Fact]
    public void OpenAndAgeClasses_PointsView_ListsEachLifterOnce()
    {
        // Arrange
        RegisterHttpClient(participations: OpenAndAgeClassesMeet(), calculatePlaces: true, resultMode: OpenAndAgeClasses);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".points-results").ShouldNotBeNull());
        TableNames(cut).ShouldBe(["Bjarni Opni", "Ásgeir Miðjuson", "Gunnar Ungi"]);
    }

    [Fact]
    public void OpenAndAgeClasses_IsIgnored_AtMeetThatRanksEachAgeCategoryAlone()
    {
        // Arrange
        RegisterHttpClient(participations: OpenAndAgeClassesMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.FindAll(".results-group h3").Select(h => h.TextContent).ShouldBe(["Karlar — Unglingaflokkur", "Karlar — Opinn flokkur"]);
        TableNames(cut).ShouldBe(["Gunnar Ungi", "Bjarni Opni", "Ásgeir Miðjuson"]);
    }

    [Fact]
    public void ShowsNoMatchMessage_WhenNoLifterPassesTheFilters()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "f", ageCategory: "junior");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.Trim().ShouldBe("0 af 6 keppendum"));
        cut.Find(".meet-message").TextContent.Trim().ShouldBe("Enginn keppandi passar við valið.");
        cut.FindAll(".results-table").Count.ShouldBe(0);
    }

    [Fact]
    public void Filters_DoNotAffectTeamStandings()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet(), teamPoints: MakeTeamPoints());

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "f", ageCategory: "junior");

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#lidakeppni").ShouldNotBeNull());
        cut.FindAll(".standings-row").Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(".filter-gender", 1, "http://localhost/meets/test-meet?gender=f")]
    [InlineData(".filter-gender", 2, "http://localhost/meets/test-meet?gender=m")]
    [InlineData(".filter-age", 3, "http://localhost/meets/test-meet?ageCategory=masters1")]
    public void ChoosingAFilter_StoresItInAddress(string group, int index, string expected)
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(group).ShouldNotBeNull());

        // Act
        cut.FindAll($"{group} button")[index].Click();

        // Assert
        _context.Services.GetRequiredService<NavigationManager>().Uri.ShouldBe(expected);
    }

    [Theory]
    [InlineData(".filter-gender")]
    [InlineData(".filter-age")]
    public void ChoosingAll_RemovesFilterFromAddress(string group)
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(gender: "f", ageCategory: "open");
        cut.WaitForAssertion(() => cut.Find(group).ShouldNotBeNull());

        // Act
        cut.FindAll($"{group} button")[0].Click();

        // Assert
        string uri = _context.Services.GetRequiredService<NavigationManager>().Uri;
        uri.ShouldBe(group == ".filter-gender"
            ? "http://localhost/meets/test-meet?ageCategory=open"
            : "http://localhost/meets/test-meet?gender=f");
    }

    [Fact]
    public void TogglingRecords_StoresItInAddress()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".filter-records").ShouldNotBeNull());

        // Act
        cut.Find(".filter-records").Click();

        // Assert
        _context.Services.GetRequiredService<NavigationManager>().Uri.ShouldBe("http://localhost/meets/test-meet?records=true");
    }

    [Fact]
    public void TogglingRecordsOff_RemovesItFromAddress()
    {
        // Arrange
        RegisterHttpClient(participations: FilterMeet());
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(records: "true");
        cut.WaitForAssertion(() => cut.Find(".filter-records").ShouldNotBeNull());

        // Act
        cut.Find(".filter-records").Click();

        // Assert
        _context.Services.GetRequiredService<NavigationManager>().Uri.ShouldBe("http://localhost/meets/test-meet");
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
        RegisterHttpClient(isAdmin: true, management: new MeetManagement(false, false, false, [], true, true));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = _context.Render<MeetDetailsPage>(
            parameters => parameters.Add(p => p.Slug, "test-meet"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement link = cut.FindAll("nav.meet-bar a").Single(a => a.TextContent == "Skrá úrslit");
            link.GetAttribute("href").ShouldBe("/meets/test-meet/results");
        });
        cut.FindAll(".meet-header a[href='/meets/test-meet/results']").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheMeetBarFirst_WithTheMeetPageAsCurrent()
    {
        // Arrange
        RegisterHttpClient(isAdmin: true, management: new MeetManagement(true, false, false, [], true, true));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("nav.meet-bar a[aria-current='page']").TextContent.ShouldBe("Mótssíða"));
        IElement bar = cut.Find("nav.meet-bar");
        bar.NextElementSibling.ShouldNotBeNull().ClassList.ShouldContain("meet-header");
    }

    [Fact]
    public void LeavesOutTheMeetBar_WhenTheMeetPageWouldBeItsOnlyLink()
    {
        // Arrange
        RegisterHttpClient(isSignedIn: true, management: new MeetManagement(false, false, false, [], false, false));

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header").ShouldNotBeNull());
        cut.FindAll("nav.meet-bar").ShouldBeEmpty();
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
    public void ShowsOpenRegistrationMessageWithoutNamesOrCount_WhileRegistrationIsOpen()
    {
        // Arrange
        RegisterHttpClient(
            participations: [MakeParticipation()],
            startDate: new DateOnly(2027, 2, 6),
            isUpcoming: true,
            isRegistrationOpen: true,
            registeredLifters: [MakeRegisteredLifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim()
            .ShouldBe("Skráning er opin til 16.01.2027. Listi yfir keppendur birtist þegar henni lýkur."));
        cut.FindAll("h2#skradir").Count.ShouldBe(0);
        cut.FindAll(".registration-name").Count.ShouldBe(0);
        cut.FindAll(".meet-header-tags .meet-tag").ShouldNotContain(t => t.TextContent.Contains("skráð", StringComparison.Ordinal) || t.TextContent.Contains("keppend", StringComparison.Ordinal));
    }

    [Fact]
    public void ShowsVisitorTheSignInStep_WhileRegistrationIsOpen()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2027, 2, 6),
            isUpcoming: true,
            publishedResults: false,
            isRegistrationOpen: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-request-login").TextContent.ShouldBe("Skrá inn"));
        cut.Find(".meet-request-card .claim-row-meta").TextContent.ShouldBe("Skráðu þig inn til að óska eftir skráningu.");
    }

    [Fact]
    public void ShowsOpenRegistrationMessageWithoutNamesOrCount_ToSignedInUserWhoIsNotGlobalAdmin()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2027, 2, 6),
            isUpcoming: true,
            publishedResults: false,
            isRegistrationOpen: true,
            registeredLifters: [MakeRegisteredLifter("Anna Jónsdóttir")],
            isSignedIn: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim()
            .ShouldBe("Skráning er opin til 16.01.2027. Listi yfir keppendur birtist þegar henni lýkur."));
        cut.FindAll("h2#skradir").Count.ShouldBe(0);
        cut.FindAll(".registration-name").Count.ShouldBe(0);
        cut.FindAll(".registration-open-notice").Count.ShouldBe(0);
        cut.FindAll(".meet-header-tags .meet-tag").ShouldNotContain(t => t.TextContent.Contains("skráð", StringComparison.Ordinal));
    }

    [Fact]
    public void ShowsRegisteredLiftersWithKraftOnlyNotice_ToGlobalAdminWhileRegistrationIsOpen()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2027, 2, 6),
            isUpcoming: true,
            publishedResults: false,
            isRegistrationOpen: true,
            registeredLifters: [MakeRegisteredLifter("Anna Jónsdóttir"), MakeRegisteredLifter("Jón Jónsson")],
            isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir").TextContent.ShouldBe("Skráðir keppendur"));
        cut.Find(".registration-open-notice").TextContent.Trim()
            .ShouldBe("Skráning er opin til 16.01.2027. Aðeins KRAFT sér listann þar til henni lýkur.");
        cut.FindAll(".registration-name").Select(n => n.TextContent).ShouldBe(["Anna Jónsdóttir", "Jón Jónsson"]);
        cut.FindAll(".meet-header-tags .meet-tag").ShouldContain(t => t.TextContent == "2 skráðir");
        cut.FindAll(".section-nav-link").ShouldHaveSingleItem().GetAttribute("href").ShouldBe("/meets/test-meet#skradir");
        cut.FindAll(".unpublished-notice").Count.ShouldBe(0);
        cut.FindAll(".meet-message").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsKraftOnlyNoticeAndNobodyRegisteredMessage_ToGlobalAdminWhileRegistrationIsOpenWithNobodyRegistered()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2027, 2, 6),
            isUpcoming: true,
            publishedResults: false,
            isRegistrationOpen: true,
            registeredLifters: [],
            isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim().ShouldBe("Enginn skráður enn."));
        cut.Find(".registration-open-notice").TextContent.Trim()
            .ShouldBe("Skráning er opin til 16.01.2027. Aðeins KRAFT sér listann þar til henni lýkur.");
        cut.FindAll("h2#skradir").Count.ShouldBe(0);
        cut.FindAll(".section-nav").Count.ShouldBe(0);
        cut.FindAll(".unpublished-notice").Count.ShouldBe(0);
        cut.FindAll(".meet-header-tags .meet-tag").ShouldNotContain(t => t.TextContent.Contains("skráð", StringComparison.Ordinal));
    }

    [Fact]
    public void ListsRegisteredLiftersWithRegistrationCount_AfterMeetWithoutResults()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2026, 12, 19),
            publishedResults: false,
            showsRegistrations: true,
            registeredLifters: [MakeRegisteredLifter("Anna Jónsdóttir"), MakeRegisteredLifter("Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir").TextContent.ShouldBe("Skráðir keppendur"));
        cut.FindAll(".registration-name").Select(n => n.TextContent).ShouldBe(["Anna Jónsdóttir", "Jón Jónsson"]);
        cut.FindAll(".meet-header-tags .meet-tag").ShouldContain(t => t.TextContent == "2 skráðir");
        cut.FindAll(".meet-message").Count.ShouldBe(0);
    }

    [Fact]
    public void CountsOneRegisteredLifterInSingular()
    {
        // Arrange
        RegisterHttpClient(
            startDate: new DateOnly(2027, 1, 9),
            isUpcoming: true,
            showsRegistrations: true,
            registeredLifters: [MakeRegisteredLifter("Anna Jónsdóttir")]);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-header-tags .meet-tag").ShouldContain(t => t.TextContent == "1 skráður"));
    }

    [Fact]
    public void ShowsMeetDateMessage_WhenRegistrationClosedWithNobodyRegistered()
    {
        // Arrange
        RegisterHttpClient(startDate: new DateOnly(2027, 1, 9), isUpcoming: true, showsRegistrations: true, registeredLifters: []);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim().ShouldBe("Mótið fer fram 09.01.2027."));
        cut.FindAll("h2#skradir").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoResultsMessage_WhenPastMeetHasNobodyRegistered()
    {
        // Arrange
        RegisterHttpClient(startDate: new DateOnly(2026, 12, 19), showsRegistrations: true, registeredLifters: []);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.Trim().ShouldBe("Engin úrslit hafa verið skráð."));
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
            teamPoints: MakeTeamPoints(),
            isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice > span").TextContent.Trim().ShouldBe("Úrslit eru ekki birt. Aðeins stjórnendur sjá þau."));
        cut.Find("h2#urslit").ShouldNotBeNull();
        cut.Find("h2#lidakeppni").ShouldNotBeNull();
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowsPublishButtonInNotice_WhenAdminAndMeetIsUnpublished(bool hasResults)
    {
        // Arrange
        List<MeetParticipation> participations = hasResults ? [MakeParticipation()] : [];
        RegisterHttpClient(participations: participations, publishedResults: false, isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice button").TextContent.Trim().ShouldBe("Birta úrslit"));
        cut.Find(".unpublished-notice button").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void ShowsNoPublishButton_WhenAdminAndMeetIsPublished()
    {
        // Arrange
        RegisterHttpClient(participations: [MakeParticipation()], isAdmin: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#urslit").ShouldNotBeNull());
        PublishButtons(cut).Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoPublishButton_WhenVisitorAndMeetIsUnpublished()
    {
        // Arrange
        RegisterHttpClient(participations: [MakeParticipation()], publishedResults: false);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#meet-title").ShouldNotBeNull());
        PublishButtons(cut).Count.ShouldBe(0);
    }

    [Fact]
    public void RemovesNoticeAndKeepsView_WhenPublishingSucceeds()
    {
        // Arrange
        RegisterPublishingClient();
        PublishingHandler publishing = _publishingHandler!;
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice button"));
        string uri = _context.Services.GetRequiredService<NavigationManager>().Uri;

        // Act
        cut.Find(".unpublished-notice button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".unpublished-notice").Count.ShouldBe(0));
        publishing.PublishRequests.ShouldBe(1);
        cut.FindAll(".data-loader-status").Count.ShouldBe(0);
        cut.Find("h2#urslit").ShouldNotBeNull();
        _context.Services.GetRequiredService<NavigationManager>().Uri.ShouldBe(uri);
    }

    [Fact]
    public void DisablesPublishButtonAndSendsOneRequest_WhilePublishingRuns()
    {
        // Arrange
        RegisterPublishingClient();
        PublishingHandler publishing = _publishingHandler!;
        publishing.Hold();
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice button"));

        // Act
        cut.Find(".unpublished-notice button").Click();
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice button").HasAttribute("disabled").ShouldBeTrue());
        cut.Find(".unpublished-notice button").Click();

        // Assert
        publishing.PublishRequests.ShouldBe(1);
        publishing.Release();
        cut.WaitForAssertion(() => cut.FindAll(".unpublished-notice").Count.ShouldBe(0));
        publishing.PublishRequests.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowsErrorInNoticeAndEnablesButton_WhenPublishingFails(bool throws)
    {
        // Arrange
        RegisterPublishingClient();
        PublishingHandler publishing = _publishingHandler!;
        publishing.Fail(throws);
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice button"));

        // Act
        cut.Find(".unpublished-notice button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice [role=alert]").TextContent.Trim().ShouldBe("Villa kom upp. Reyndu aftur síðar."));
        cut.Find(".unpublished-notice button").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void ClearsError_WhenPublishButtonIsPressedAgain()
    {
        // Arrange
        RegisterPublishingClient();
        PublishingHandler publishing = _publishingHandler!;
        publishing.Fail(throws: false);
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice button"));
        cut.Find(".unpublished-notice button").Click();
        cut.WaitForAssertion(() => cut.Find(".unpublished-notice [role=alert]"));
        publishing.Hold();

        // Act
        cut.Find(".unpublished-notice button").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".unpublished-notice [role=alert]").Count.ShouldBe(0));
        publishing.Release();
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

    [Fact]
    public void ShowsCountryColumnNamedLand_AndNoClub_WhenMeetIsInternational()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(club: "ISL", country: Norway)];
        RegisterHttpClient(participations: participations, isInternational: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.FindAll(".results-table thead th").Select(h => h.TextContent.Trim()).ShouldContain("Land");
        cut.FindAll(".results-table thead th").Select(h => h.TextContent.Trim()).ShouldNotContain("Félag");
        cut.Find(".results-table td.col-country .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".results-table td.col-country .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".results-table td.col-country .country-flag-code").Count.ShouldBe(0);
        cut.Find(".results-list .line-club .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".results-list .line-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".results-list .line-club .country-flag-code").Count.ShouldBe(0);
        cut.FindAll(".result-club").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsCountry_WhenMeetIsInternationalAndNoLifterHasAClub()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(country: Norway)];
        RegisterHttpClient(participations: participations, isInternational: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.Find(".results-table td.col-country .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".results-table td.col-country .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".results-table td.col-country .country-flag-code").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsOnlyYearOfBirthUnderName_WhenMeetHidesBodyWeight()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation()];
        RegisterHttpClient(participations: participations, showBodyWeight: false);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.Find(".results-table .result-meta").TextContent.ShouldBe("1990");
        cut.Find(".results-list .result-meta").TextContent.ShouldBe("1990");
    }

    [Fact]
    public void ShowsOnlyYearOfBirthUnderName_ForALifterWhoseBodyWeightIsWithheld()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(participationId: 1, athlete: "Jón Jónsson", rank: 1),
            MakeParticipation(participationId: 2, athlete: "Páll Pálsson", rank: 2) with { BodyWeight = null },
        ];
        RegisterHttpClient(participations: participations);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.FindAll(".results-table .result-meta").Select(m => m.TextContent).ShouldBe(["1990 · 82,50 kg", "1990"]);
        cut.FindAll(".results-list .result-meta").Select(m => m.TextContent).ShouldBe(["1990 · 82,50 kg", "1990"]);
    }

    [Fact]
    public void ShowsYearOfBirthAndBodyWeightUnderName_WhenMeetShowsBodyWeight()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation()];
        RegisterHttpClient(participations: participations);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.Find(".results-table .result-meta").TextContent.ShouldBe("1990 · 82,50 kg");
        cut.Find(".results-list .result-meta").TextContent.ShouldBe("1990 · 82,50 kg");
    }

    [Fact]
    public void PointsView_ShowsCountry_AndNoClub_WhenMeetIsInternational()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(ipfPoints: 80m, pointsRank: 1, club: "ISL", country: Norway),
        ];
        RegisterHttpClient(participations: participations, calculatePlaces: true, isInternational: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".points-results").ShouldNotBeNull());
        cut.FindAll(".points-results .results-table thead th").Select(h => h.TextContent.Trim()).ShouldContain("Land");
        cut.Find(".points-results .results-table td.col-country .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".points-results .results-table td.col-country .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".points-results .results-table td.col-country .country-flag-code").Count.ShouldBe(0);
        cut.Find(".points-results .results-list .line-club .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".points-results .results-list .line-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".points-results .results-list .line-club .country-flag-code").Count.ShouldBe(0);
        cut.FindAll(".points-results .result-club").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsClubAndNoCountry_WhenMeetIsDomestic()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(ipfPoints: 80m, pointsRank: 1, club: "KFR", country: Norway),
        ];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table").ShouldNotBeNull());
        cut.FindAll(".results-table thead th").Select(h => h.TextContent.Trim()).ShouldContain("Félag");
        cut.Find(".results-table td.col-club").TextContent.Trim().ShouldBe("KFR");
        cut.FindAll(".country-flag").Count.ShouldBe(0);
    }

    [Fact]
    public void PointsView_ShowsClubAndNoCountry_WhenMeetIsDomestic()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(ipfPoints: 80m, pointsRank: 1, club: "KFR", country: Norway),
        ];
        RegisterHttpClient(participations: participations, calculatePlaces: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage(view: "points");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".points-results").ShouldNotBeNull());
        cut.Find(".points-results .results-table td.col-club").TextContent.Trim().ShouldBe("KFR");
        cut.FindAll(".country-flag").Count.ShouldBe(0);
    }

    [Fact]
    public void Registrations_ShowCountry_AndNoClub_WhenMeetIsInternational()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(club: "ISL", country: Norway)];
        RegisterHttpClient(participations: participations, isUpcoming: true, isInternational: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir").ShouldNotBeNull());
        cut.Find(".registration-meta .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".registration-meta .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".registration-meta .country-flag-code").Count.ShouldBe(0);
        cut.Find(".registration-meta").TextContent.ShouldNotContain("ISL");
    }

    [Fact]
    public void Registrations_ShowClubAndNoCountry_WhenMeetIsDomestic()
    {
        // Arrange
        List<MeetParticipation> participations = [MakeParticipation(club: "KFR", country: Norway)];
        RegisterHttpClient(participations: participations, isUpcoming: true);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#skradir").ShouldNotBeNull());
        cut.Find(".registration-meta").TextContent.Trim().ShouldBe("1990, KFR");
        cut.FindAll(".country-flag").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsAgeGroupTagsAfterEquipmentTag_WhenMeetIsLimited()
    {
        // Arrange
        RegisterHttpClient(
            participations: [MakeParticipation(participationId: 1)],
            ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-header-tags .meet-tag").Select(t => t.TextContent.Trim())
            .ShouldBe(["Powerlifting", "Klassískt", "Unglingar", "Opinn flokkur", "1 keppandi"]));
    }

    [Fact]
    public void ShowsNoAgeGroupTag_WhenMeetIsForEveryGroup()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-header-tags .meet-tag").Select(t => t.TextContent.Trim())
            .ShouldBe(["Powerlifting", "Klassískt"]));
    }

    [Fact]
    public void ShowsNoAgeGroupTag_WhenMeetIsForOpenOnly()
    {
        // Arrange
        RegisterHttpClient(ageGroups: MeetAgeGroups.Open);

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-header-tags .meet-tag").Select(t => t.TextContent.Trim())
            .ShouldBe(["Powerlifting", "Klassískt"]));
    }

    public void Dispose()
    {
        _meetSwitchHandler?.Dispose();
        _publishingHandler?.Dispose();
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

    // Two genders, two age categories; Gunnar is disqualified but set a record before bombing out.
    private static List<MeetParticipation> FilterMeet() =>
    [
        MakeParticipation(participationId: 1, athlete: "Anna Önnudóttir", gender: "Konur", weightCategory: "63", ipfPoints: 60m, pointsRank: 2, hasRecord: true),
        MakeParticipation(participationId: 2, athlete: "Bára Báru", gender: "Konur", weightCategory: "63", ipfPoints: 65m, pointsRank: 1, ageCategory: "Öldungaflokkur 1", ageCategorySlug: "masters1"),
        MakeParticipation(participationId: 3, athlete: "Davíð Davíðsson", gender: "Karlar", ipfPoints: 80m, pointsRank: 1),
        MakeParticipation(participationId: 4, athlete: "Einar Einarsson", gender: "Karlar", ipfPoints: 70m, pointsRank: 2, ageCategory: "Öldungaflokkur 1", ageCategorySlug: "masters1", hasRecord: true),
        MakeParticipation(participationId: 5, athlete: "Gunnar Gunnarsson", gender: "Karlar", ipfPoints: 0m, ageCategory: "Öldungaflokkur 1", ageCategorySlug: "masters1", disqualified: true, hasRecord: true),
        MakeParticipation(participationId: 6, athlete: "Jón Jónsson", gender: "Karlar", weightCategory: "93", ipfPoints: 60m, pointsRank: 3, ageCategory: "Unglingaflokkur", ageCategorySlug: "junior"),
    ];

    // Gunnar is a junior who is third in the open class and first among juniors.
    private static List<MeetParticipation> OpenAndAgeClassesMeet() =>
    [
        MakeParticipation(participationId: 1, athlete: "Bjarni Opni", gender: "Karlar", weightCategory: "105", ipfPoints: 88m, pointsRank: 1, rank: 1, ageCategoryPlace: 1),
        MakeParticipation(participationId: 2, athlete: "Ásgeir Miðjuson", gender: "Karlar", weightCategory: "105", ipfPoints: 83m, pointsRank: 2, rank: 2, ageCategoryPlace: 2),
        MakeParticipation(participationId: 3, athlete: "Gunnar Ungi", gender: "Karlar", weightCategory: "105", ipfPoints: 78m, pointsRank: 3, rank: 3, ageCategoryPlace: 1, ageCategory: "Unglingaflokkur", ageCategorySlug: "junior"),
    ];

    private static IReadOnlyList<IElement> PublishButtons(IRenderedComponent<MeetDetailsPage> cut) =>
        [.. cut.FindAll("button").Where(b => b.TextContent.Trim() == "Birta úrslit")];

    private static List<string> TableNames(IRenderedComponent<MeetDetailsPage> cut) =>
        [.. cut.FindAll(".results-table .result-name").Select(a => a.TextContent)];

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
        decimal total = 600m,
        string ageCategory = "Opinn flokkur",
        string ageCategorySlug = "open",
        bool hasRecord = false,
        string club = "",
        ParticipationCountry? country = null,
        int rank = 1,
        int? ageCategoryPlace = null) =>
        new(
            ParticipationId: participationId,
            MeetId: 1,
            Rank: rank,
            Athlete: athlete,
            AthleteSlug: athleteSlug,
            Gender: gender,
            YearOfBirth: 1990,
            AgeCategory: ageCategory,
            AgeCategorySlug: ageCategorySlug,
            WeightCategory: weightCategory,
            Club: club,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: country ?? new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 82.5m,
            Total: total,
            IpfPoints: ipfPoints,
            Disqualified: disqualified,
            Attempts: attempts ?? [])
        {
            WeightCategoryMaxWeight = WeightClassLimit.For(weightCategory),
            PointsRank = pointsRank,
            HasRecord = hasRecord,
            AgeCategoryPlace = ageCategoryPlace,
        };

    private static MeetRegisteredLifter MakeRegisteredLifter(string name) =>
        new(
            name,
            name.ToLowerInvariant().Replace(' ', '-'),
            "Konur",
            1995,
            "Opinn flokkur",
            "open",
            "63",
            63m,
            "Stjarnan",
            null,
            new ParticipationCountry("ISL", "IS", "Ísland"),
            null);

    private static MeetTeamPointsResponse MakeTeamPoints() =>
        new(true, [], [new TeamCompetitionStanding(1, "Ármann", "ÁRM", "armann", null, 12)], []);

    private IRenderedComponent<MeetDetailsPage> RenderPage(
        string? view = null,
        string? gender = null,
        string? ageCategory = null,
        string? records = null)
    {
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(navigation.GetUriWithQueryParameters(
            "/meets/test-meet",
            new Dictionary<string, object?>
            {
                ["view"] = view,
                ["gender"] = gender,
                ["ageCategory"] = ageCategory,
                ["records"] = records,
            }));

        return _context.Render<MeetDetailsPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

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
        MeetTeamPointsResponse? teamPoints = null,
        bool isAdmin = false,
        bool isClassic = true,
        bool isInternational = false,
        bool showBodyWeight = true,
        string resultMode = "Standard",
        MeetAgeGroups ageGroups = MeetAgeGroups.None,
        bool isRegistrationOpen = false,
        bool showsRegistrations = false,
        List<MeetRegisteredLifter>? registeredLifters = null,
        bool isSignedIn = false,
        MeetManagement? management = null)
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
            teamPoints,
            isClassic,
            isInternational,
            showBodyWeight,
            resultMode,
            ageGroups,
            isRegistrationOpen: isRegistrationOpen,
            showsRegistrations: showsRegistrations,
            registeredLifters: registeredLifters,
            management: management);

        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _context.Services.AddScoped<MyAthleteState>();
        RegisterLiveMeetFeed();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (isAdmin)
        {
            authorization.SetAuthorized("admin").SetRoles("Admin");
        }
        else if (isSignedIn)
        {
            authorization.SetAuthorized("anna");
        }

        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // None of these meets is ongoing, so the feed is never asked for a stream.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The feed and its client are disposed by the DI container.")]
    private void RegisterLiveMeetFeed()
    {
        _context.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        _context.Services.AddSingleton(new LiveMeetFeed(new HttpClient(new FailingHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") }, TimeProvider.System));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterPublishingClient()
    {
        PublishingHandler handler = new(new MeetDetailsPageMockHandler([MakeParticipation()], publishedResults: false));
        _context.Services.AddSingleton(new HttpClient(handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _context.Services.AddScoped<MyAthleteState>();
        RegisterLiveMeetFeed();
        _context.AddAuthorization().SetAuthorized("admin").SetRoles("Admin");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _publishingHandler = handler;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterMeetSwitchClient()
    {
        MeetSwitchHandler handler = new();
        _meetSwitchHandler = handler;
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _context.Services.AddScoped<MyAthleteState>();
        RegisterLiveMeetFeed();
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullMeetHttpClient()
    {
        NullMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddScoped<MyAthleteState>();
        RegisterLiveMeetFeed();
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingMeetHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddScoped<MyAthleteState>();
        RegisterLiveMeetFeed();
        _context.AddAuthorization();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // A signed-in admin of Stjarnan with one lifter registered for the meet.
    // Answers the publish request as the API does, and serves the meet as published once it succeeded.
    private sealed class PublishingHandler(HttpMessageHandler meet) : DelegatingHandler(meet)
    {
        private TaskCompletionSource? _held;
        private bool _fails;
        private bool _throws;
        private bool _published;
        private int _publishRequests;

        public int PublishRequests => Volatile.Read(ref _publishRequests);

        public void Hold() => _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _held?.TrySetResult();

        public void Fail(bool throws)
        {
            _fails = true;
            _throws = throws;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (request.Method == HttpMethod.Post && path == "/meets/test-meet/results/publish")
            {
                Interlocked.Increment(ref _publishRequests);
                if (_held is not null)
                {
                    await _held.Task.WaitAsync(cancellationToken);
                }

                if (_fails)
                {
                    _fails = false;
                    return _throws
                        ? throw new HttpRequestException("Unreachable")
                        : new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }

                _published = true;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            HttpResponseMessage response = await base.SendAsync(request, cancellationToken);

            if (_published && path == "/meets/test-meet")
            {
                MeetDetails? details = await response.Content.ReadFromJsonAsync<MeetDetails>(cancellationToken);
                response.Content = JsonContent.Create(details! with { PublishedResults = true });
            }

            return response;
        }
    }

    private sealed class ClubAdminHandler(HttpMessageHandler meet) : DelegatingHandler(meet)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path == "/users/me")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new CurrentUser(null, new CurrentUserClub("stjarnan", "Stjarnan"), null)),
                });
            }

            if (path.EndsWith("/nominations", StringComparison.Ordinal))
            {
                DateOnly startDate = new(2027, 2, 6);
                MeetNominations nominations = new(
                    "test-meet",
                    "Test Meet",
                    startDate,
                    IsChampionship: false,
                    MeetAgeGroups.None,
                    new DateOnly(2027, 1, 6),
                    RegistrationDeadlines.For(startDate),
                    NominationWindow.Open,
                    CanWithdraw: true,
                    "stjarnan",
                    "Stjarnan",
                    [new RegisteredLifter(1, "katrin", "Katrín Jónsdóttir", 2005, "open", "Opinn flokkur", 3, "63", CanChange: true, HasParticipation: false, [], new NominationMarks(false, false, false, [], null, startDate, false))],
                    [],
                    [],
                    []);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(nominations) });
            }

            return base.SendAsync(request, cancellationToken);
        }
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

    private sealed class MeetSwitchHandler : HttpMessageHandler
    {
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;
            lock (_requestedPaths)
            {
                _requestedPaths.Add(path);
            }

            string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string slug = parts[1];

            object body = parts.Length == 2
                ? new MeetDetails(
                    MeetId: 1,
                    Title: slug,
                    Slug: slug,
                    Location: "Reykjavík",
                    Text: string.Empty,
                    StartDate: new DateOnly(2024, 3, 15),
                    EndDate: null,
                    Type: "Powerlifting",
                    MeetTypeId: 1,
                    ResultMode: "Standard",
                    CalculatePlaces: false,
                    IsInTeamCompetition: false,
                    ShowBodyWeight: true,
                    PublishedInCalendar: true,
                    PublishedResults: true,
                    RecordsPossible: false,
                    IsClassic: true,
                    ShowTeamPoints: false,
                    Disciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
                    PhotoCount: 0,
                    IsUpcoming: false,
                    IsInternational: false,
                    RegistrationOpensOn: null,
                    IsChampionship: false,
                    AgeGroups: MeetAgeGroups.None,
                    IsRegistrationOpen: false,
                    ShowsRegistrations: false,
                    IsOngoing: false)
                : new List<MeetParticipation>
                {
                    MakeParticipation(athlete: $"Athlete of {slug}", attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)]),
                };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(body, body.GetType()),
            });
        }
    }
}
