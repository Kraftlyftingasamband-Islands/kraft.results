using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Web.Client.Features.Clubs;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs;

public sealed class CreateClubPageTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki gögn...");
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsTeamForm_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
        });
    }

    [Fact]
    public void PreviewsClubHeaderFromCurrentValues()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();
        cut.WaitForAssertion(() => cut.Find("#title"));

        // Act
        cut.Find("#title-short").Input("BOL");
        cut.Find("#title-full").Input("Ungmennafélag Bolungarvíkur");

        // Assert
        AngleSharp.Dom.IElement preview = cut.Find("#club-preview");
        preview.QuerySelector("h2")!.TextContent.ShouldBe("Ungmennafélag Bolungarvíkur");
        preview.QuerySelector(".club-hero-short")!.TextContent.ShouldBe("BOL");
        preview.QuerySelector(".team-logo-fallback-text")!.TextContent.ShouldBe("BOL");
        preview.QuerySelector("h1").ShouldBeNull();
        cut.FindAll("h1").Count.ShouldBe(1);
    }

    [Fact]
    public void PreviewsMissingName_WhenFullTitleIsEmpty()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#club-preview h2").TextContent.ShouldBe("Nafn vantar"));
    }

    [Fact]
    public void ShowsSaveBarWithCancelBeforeSave()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            string[] actions = [.. cut.FindAll(".save-bar .save-bar-cancel, .save-bar button[type='submit']").Select(a => a.TextContent.Trim())];
            actions.ShouldBe(["Hætta við", "Vista"]);
        });
    }

    [Fact]
    public void ShowsUnsavedChanges_WhenAValueIsTyped()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();
        cut.WaitForAssertion(() => cut.Find("#title"));
        cut.Find(".save-bar-status").TextContent.ShouldNotContain("Óvistaðar breytingar");

        // Act
        cut.Find("#title").Input("Bolungarvík");

        // Assert
        cut.Find(".save-bar-status").TextContent.ShouldContain("Óvistaðar breytingar");
    }

    [Fact]
    public void TogglesPreviewOnPhone()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();
        cut.WaitForAssertion(() => cut.Find("#club-preview-toggle"));

        // Act
        cut.Find("#club-preview-toggle").Click();

        // Assert
        cut.Find("#club-preview-toggle").GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find("#club-preview").ClassList.ShouldContain("is-open");
    }

    [Fact]
    public void ShowsValidationMessages_WhenSubmittedEmpty()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();
        cut.WaitForAssertion(() => cut.Find("form"));

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.Find("#title-error").TextContent.ShouldContain("Nafn er skylda");
    }

    [Fact]
    public void ShowsErrorAndKeepsValues_WhenSaveFails()
    {
        // Arrange
        RegisterHttpClient(saveStatus: HttpStatusCode.InternalServerError);
        IRenderedComponent<CreateClubPage> cut = _context.Render<CreateClubPage>();
        cut.WaitForAssertion(() => cut.Find("#title"));
        cut.Find("#title").Input("Bolungarvík");
        cut.Find("#title-short").Input("BOL");
        cut.Find("#title-full").Input("Ungmennafélag Bolungarvíkur");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#club-form-error").TextContent.ShouldContain("Villa kom upp"));
        cut.Find("#title").GetAttribute("value").ShouldBe("Bolungarvík");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private void RegisterImageConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(bool delay = false, HttpStatusCode saveStatus = HttpStatusCode.Created)
    {
        CreateClubPageMockHandler handler = new(delay, saveStatus);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        RegisterImageConfiguration();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        RegisterImageConfiguration();
    }

    private sealed class CreateClubPageMockHandler(bool delay = false, HttpStatusCode saveStatus = HttpStatusCode.Created) : HttpMessageHandler
    {
        private static readonly List<CountrySummary> DefaultCountries =
        [
            new("ISL", "Iceland"),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (request.Method == HttpMethod.Post)
            {
                return new HttpResponseMessage(saveStatus);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(DefaultCountries),
            };
        }
    }
}
