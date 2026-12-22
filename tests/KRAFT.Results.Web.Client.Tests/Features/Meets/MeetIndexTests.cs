using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetIndexTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient([], delay: true);

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki mót...");
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void WhenMeetsInMarch_GroupHeaderUsesIcelandicMonthName()
    {
        // Arrange
        List<MeetSummary> meets =
        [
            Meet("nationals-2024", new DateOnly(2024, 3, 15)),
        ];
        RegisterHttpClient(meets);

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h2.meet-month-heading").TextContent.Trim().ShouldBe("Mars");
        });
    }

    [Fact]
    public void ShowsMeetRows_WhenMeetsAreLoaded()
    {
        // Arrange
        List<MeetSummary> meets =
        [
            Meet("nationals-2024", new DateOnly(2024, 3, 15)),
            Meet("spring-cup-2024", new DateOnly(2024, 4, 20)),
        ];
        RegisterHttpClient(meets);

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("a.meet-row").Count.ShouldBe(2);
            cut.FindAll(".meet-card").ShouldBeEmpty();
        });
    }

    [Fact]
    public void YearNavRemainsVisible_WhileLoading()
    {
        // Arrange
        RegisterHttpClient([], delay: true);

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert — YearNav is outside DataLoader and always renders
        cut.Find(".year-nav").ShouldNotBeNull();
    }

    [Fact]
    public void GroupsMeetsUnderMonthHeadingsInResponseOrder()
    {
        // Arrange
        List<MeetSummary> meets =
        [
            Meet("jan-b", new DateOnly(2024, 1, 18)),
            Meet("jan-a", new DateOnly(2024, 1, 18)),
            Meet("feb", new DateOnly(2024, 2, 1)),
            Meet("des", new DateOnly(2024, 12, 5)),
        ];
        RegisterHttpClient(meets);

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".meet-month-heading").Select(x => x.TextContent).ShouldBe(["Janúar", "Febrúar", "Desember"]);
            cut.FindAll(".meet-month")[0].QuerySelectorAll("a.meet-row").Select(x => x.GetAttribute("href"))
                .ShouldBe(["/meets/jan-b", "/meets/jan-a"]);
        });
    }

    [Fact]
    public void WhenYearHasNoMeets_ShowsEmptyMessage()
    {
        // Arrange
        RegisterHttpClient([]);

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2031));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".meet-index-empty").TextContent.ShouldBe("Engin mót skráð árið 2031.");
            cut.FindAll(".meet-month").ShouldBeEmpty();
        });
    }

    [Fact]
    public void YearPage_LabelsYearNavMot()
    {
        // Arrange
        RegisterHttpClient([], delay: true);

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.Find(".year-label").TextContent.ShouldBe("Mót");
    }

    [Fact]
    public void Overview_IsHeadedMotWithoutYearNav()
    {
        // Arrange
        RegisterOverview(new MeetOverview([], []));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Mót");
        cut.FindAll(".year-nav").ShouldBeEmpty();
    }

    [Fact]
    public void Overview_ShowsUpcomingThenLatestResults()
    {
        // Arrange
        RegisterOverview(new MeetOverview([Meet("next", new DateOnly(2027, 1, 23))], [Meet("last", new DateOnly(2026, 11, 29))]));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll("h2").Select(x => x.TextContent).ShouldBe(["Framundan", "Nýjustu úrslit"]));
    }

    [Fact]
    public void Overview_MonthHeadingsIncludeTheYear()
    {
        // Arrange
        RegisterOverview(new MeetOverview(
            [Meet("a", new DateOnly(2027, 1, 23)), Meet("b", new DateOnly(2027, 2, 6))],
            [Meet("c", new DateOnly(2026, 11, 29))]));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll("h3.meet-month-heading").Select(x => x.TextContent)
                .ShouldBe(["Janúar 2027", "Febrúar 2027", "Nóvember 2026"]));
    }

    [Fact]
    public void Overview_WhenMoreThanFiveUpcoming_ShowsFirstFiveAndButton()
    {
        // Arrange
        RegisterOverview(new MeetOverview(UpcomingMeets(7), []));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            UpcomingSection(cut).QuerySelectorAll("a.meet-row").Select(x => x.GetAttribute("href"))
                .ShouldBe(["/meets/up-1", "/meets/up-2", "/meets/up-3", "/meets/up-4", "/meets/up-5"]);
            cut.Find("button.meet-overview-more").TextContent.Trim().ShouldBe("Sýna öll 7 mótin");
        });
    }

    [Fact]
    public void Overview_ShowAllButton_RevealsTheRestInPlace()
    {
        // Arrange
        RegisterOverview(new MeetOverview(UpcomingMeets(7), []));
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();
        cut.WaitForAssertion(() => cut.Find("button.meet-overview-more"));

        // Act
        cut.Find("button.meet-overview-more").Click();

        // Assert
        UpcomingSection(cut).QuerySelectorAll("a.meet-row").Length.ShouldBe(7);
        cut.FindAll("button.meet-overview-more").ShouldBeEmpty();
    }

    [Fact]
    public void Overview_WhenFiveUpcoming_ShowsNoButton()
    {
        // Arrange
        RegisterOverview(new MeetOverview(UpcomingMeets(5), []));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            UpcomingSection(cut).QuerySelectorAll("a.meet-row").Length.ShouldBe(5);
            cut.FindAll("button.meet-overview-more").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Overview_WhenNothingIsComingUp_SaysNoCalendarMeets()
    {
        // Arrange
        RegisterOverview(new MeetOverview([], [Meet("c", new DateOnly(2026, 11, 29))]));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            UpcomingSection(cut).QuerySelector(".meet-overview-empty")!.TextContent.ShouldBe("Engin mót skráð í dagatal");
            UpcomingSection(cut).QuerySelectorAll("a.meet-row").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Overview_LinksToTheYearOfTheNewestResult()
    {
        // Arrange
        RegisterOverview(new MeetOverview([], [Meet("newest", new DateOnly(2026, 11, 29)), Meet("older", new DateOnly(2025, 12, 1))]));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement link = cut.Find("a.meet-overview-more");
            link.TextContent.Trim().ShouldBe("Öll mót 2026");
            link.GetAttribute("href").ShouldBe("/meets/2026");
        });
    }

    [Fact]
    public void Overview_WhenNoResults_SaysNoResultsAndHasNoYearLink()
    {
        // Arrange
        RegisterOverview(new MeetOverview([Meet("next", new DateOnly(2027, 1, 23))], []));

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            ResultsSection(cut).QuerySelector(".meet-overview-empty")!.TextContent.ShouldBe("Engin úrslit skráð");
            cut.FindAll("a.meet-overview-more").ShouldBeEmpty();
        });
    }

    [Fact]
    public void MovingFromOverviewToYear_NeverShowsKeptOverviewData()
    {
        // Arrange
        RegisterOverview(new MeetOverview([Meet("overview-meet", new DateOnly(2027, 1, 23))], []), [Meet("year-meet", new DateOnly(2024, 3, 1))]);
        BunitPersistentComponentState state = _context.AddPersistentState();
        IRenderedComponent<MeetIndex> prerendered = _context.Render<MeetIndex>();
        prerendered.WaitForAssertion(() => prerendered.Find("a[href='/meets/overview-meet']"));
        state.TriggerOnPersisting();

        // Act
        IRenderedComponent<MeetIndex> cut = _context.Render<MeetIndex>(
            parameters => parameters.Add(p => p.Year, 2024));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("a.meet-row").Select(x => x.GetAttribute("href")).ShouldBe(["/meets/year-meet"]);
            cut.Markup.ShouldNotContain("overview-meet");
        });
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetSummary Meet(string slug, DateOnly startDate) =>
        new(slug, slug, "Reykjavík", startDate, null, "Kraftlyftingar", "Kraftlyftingar", false, false, false, false, 0);

    private static List<MeetSummary> UpcomingMeets(int count) =>
        Enumerable.Range(1, count)
            .Select(i => Meet($"up-{i}", new DateOnly(2027, 1, i)))
            .ToList();

    private static AngleSharp.Dom.IElement UpcomingSection(IRenderedComponent<MeetIndex> cut) =>
        cut.FindAll("section.meet-overview-section")[0];

    private static AngleSharp.Dom.IElement ResultsSection(IRenderedComponent<MeetIndex> cut) =>
        cut.FindAll("section.meet-overview-section")[1];

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(List<MeetSummary> meets, bool delay = false)
    {
        MockHttpMessageHandler<MeetSummary> handler = new(meets, delay);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterOverview(MeetOverview overview, List<MeetSummary>? yearMeets = null)
    {
        OverviewHttpMessageHandler handler = new(overview, yearMeets ?? []);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class OverviewHttpMessageHandler(MeetOverview overview, List<MeetSummary> yearMeets) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            JsonContent content = request.RequestUri!.AbsolutePath == "/meets/overview"
                ? JsonContent.Create(overview)
                : JsonContent.Create(yearMeets);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
