using System.Net;
using System.Net.Http.Json;

using Bunit;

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

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetSummary Meet(string slug, DateOnly startDate) =>
        new(slug, slug, "Reykjavík", startDate, null, "Kraftlyftingar", "Kraftlyftingar", false, false, false, 0);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(List<MeetSummary> meets, bool delay = false)
    {
        MockHttpMessageHandler<MeetSummary> handler = new(meets, delay);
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
}
