using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Web.Client.Features.Clubs;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs;

public sealed class EditClubPageTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki gögn...");
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTheApiAnswers404()
    {
        // Arrange
        RegisterNotFoundHttpClient();

        // Act
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Félag fannst ekki."));
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenTeamReturnsNull()
    {
        // Arrange
        RegisterNullClubHttpClient();

        // Act
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));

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
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
        });
    }

    [Fact]
    public void PreviewsLoadedClubWithItsLogo()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement preview = cut.Find("#club-preview");
            preview.QuerySelector("h2")!.TextContent.ShouldBe("Íþróttafélagið Þór");
            preview.QuerySelector(".club-hero-short")!.TextContent.ShouldBe("THO");
            preview.QuerySelector("img")!.GetAttribute("src")!.ShouldContain("thor.png");
            preview.QuerySelector("h1").ShouldBeNull();
        });
    }

    [Fact]
    public void ShowsCancelToClubPageThenSave_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement[] actions = [.. cut.Find(".save-bar").QuerySelectorAll("a, button[type='submit']")];
            actions.Select(a => a.TextContent.Trim()).ShouldBe(["Hætta við", "Vista"]);
            actions[0].GetAttribute("href").ShouldBe("/teams/thor");
        });
    }

    [Fact]
    public void ShowsNoUnsavedChanges_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty());
    }

    [Fact]
    public void LeavesWithoutAsking_AfterSuccessfulSave()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));
        cut.WaitForElement("form");
        cut.Find("#title").Input("Þór Akureyri");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/teams/thor"));
        _context.JSInterop.VerifyNotInvoke("confirm");
    }

    [Fact]
    public void ShowsShortTitleConflictAndKeepsValues_WhenShortTitleIsTaken()
    {
        // Arrange
        RegisterHttpClient(putResponse: () => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new ErrorResponse(ErrorCodes.TeamsShortTitleExists, "Short title exists")),
        });
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));
        cut.WaitForElement("form");
        cut.Find("#title-short").Input("KFA");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#club-form-error").TextContent.Trim().ShouldBe("Félag með þessa skammstöfun er þegar til."));
        cut.Find("#title-short").GetAttribute("value").ShouldBe("KFA");
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
    }

    [Fact]
    public void ShowsNotFound_WhenClubIsGoneOnSave()
    {
        // Arrange
        RegisterHttpClient(putResponse: () => new HttpResponseMessage(HttpStatusCode.NotFound));
        IRenderedComponent<EditClubPage> cut = _context.Render<EditClubPage>(
            p => p.Add(c => c.Slug, "thor"));
        cut.WaitForElement("form");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#club-form-error").TextContent.Trim().ShouldBe("Félag fannst ekki."));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNotFoundHttpClient() =>
        _context.Services.AddSingleton(new HttpClient(new NotFoundHttpMessageHandler()) { BaseAddress = new Uri("http://localhost") });

    private void RegisterImageConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(bool delay = false, Func<HttpResponseMessage>? putResponse = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        EditClubPageMockHandler handler = new(delay, putResponse ?? (() => new HttpResponseMessage(HttpStatusCode.NoContent)));
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        RegisterImageConfiguration();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullClubHttpClient()
    {
        NullClubHttpMessageHandler handler = new();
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

    private sealed class EditClubPageMockHandler(bool delay, Func<HttpResponseMessage> putResponse) : HttpMessageHandler
    {
        private readonly ClubDetails _team = new("thor", "Þór", "THO", "Íþróttafélagið Þór", "ISL", "thor.png", 2025, [], []);

        private readonly List<CountrySummary> _countries = [new("ISL", "Iceland")];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (request.Method == HttpMethod.Put)
            {
                return putResponse();
            }

            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.StartsWith("/countries", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(_countries),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_team),
            };
        }
    }

    private sealed class NullClubHttpMessageHandler : HttpMessageHandler
    {
        private readonly List<CountrySummary> _countries = [new("ISL", "Iceland")];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.StartsWith("/countries", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(_countries),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
