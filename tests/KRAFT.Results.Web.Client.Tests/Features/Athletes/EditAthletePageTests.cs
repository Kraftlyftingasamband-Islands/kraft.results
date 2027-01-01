using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Web.Client.Features.Athletes;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class EditAthletePageTests : IDisposable
{
    private readonly BunitContext _context = new();
    private EditAthletePageMockHandler? _handler;

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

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
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(p => p.Add(c => c.Slug, "nonexistent"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.Trim().ShouldBe("Keppandi fannst ekki."));
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenAthleteReturnsNull()
    {
        // Arrange
        RegisterNullAthleteHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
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
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void DoesNotLoadClubOptions_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("form").ShouldNotBeNull());
        _handler!.RequestedPaths.ShouldNotContain("/teams/options");
    }

    [Fact]
    public void ShowsAthleteForm_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
        });
    }

    [Fact]
    public void PreviewsLoadedAthlete()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement preview = cut.Find("#athlete-preview");
            preview.QuerySelector("h2")!.TextContent.ShouldBe("Jon Jonsson");
            preview.QuerySelector(".hero-tag--birth-year")!.TextContent.ShouldBe("f. 1990");
            preview.TextContent.ShouldContain("Þór");
            preview.QuerySelector("h1").ShouldBeNull();
        });
    }

    [Fact]
    public void ShowsCancelToAthletePageThenSave_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement[] actions = [.. cut.Find(".save-bar").QuerySelectorAll("a, button[type='submit']")];
            actions.Select(a => a.TextContent.Trim()).ShouldBe(["Hætta við", "Vista"]);
            actions[0].GetAttribute("href").ShouldBe("/athletes/test-athlete");
        });
    }

    [Fact]
    public void ShowsNoUnsavedChanges_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".save-bar-status").TextContent.Trim().ShouldBeEmpty());
    }

    [Fact]
    public void LeavesWithoutAsking_AfterSuccessfulSave()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));
        cut.WaitForElement("form");
        cut.Find("#first-name").Input("Jón");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/athletes/test-athlete"));
        _context.JSInterop.VerifyNotInvoke("confirm");
    }

    [Fact]
    public void ShowsCurrentClubAsTextWithLinkToAthletePage()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement club = cut.Find("#team");
            club.TextContent.ShouldBe("Þór · Breyta á síðu keppanda");
            club.QuerySelector("a")!.GetAttribute("href").ShouldBe("/athletes/test-athlete#felog");
            cut.FindAll("select#team").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsNoClub_WhenAthleteHasNoClub()
    {
        // Arrange
        RegisterHttpClient(club: null);

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() => cut.Find("#team").TextContent.ShouldBe("Ekkert félag · Breyta á síðu keppanda"));
    }

    [Fact]
    public void LeavesOutStartDateField()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
            cut.FindAll("#club-start-date").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ListsOnlyTheBirthYearEffect()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            string[] lines = [.. cut.FindAll("#athlete-preview .effects-list li").Select(l => l.TextContent)];
            lines.ShouldBe(["Aðeins fæðingarárið sést á síðunni"]);
        });
    }

    [Fact]
    public void SendsNoClubOnSave()
    {
        // Arrange
        RegisterHttpClient(club: null);
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));
        cut.WaitForElement("form");
        cut.Find("#first-name").Input("Jonas");
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();

        // Act
        cut.Find("form").Submit();

        // Assert
        Eventually.Assert(() => navigation.Uri.ShouldBe("http://localhost/athletes/test-athlete"));
        _handler!.PutBody.ShouldNotBeNull();
        _handler.PutBody.ShouldNotContain("club", Case.Insensitive);
        _handler.PutBody.ShouldContain("Jonas");
    }

    [Fact]
    public void ShowsNotFoundAndKeepsValues_WhenAthleteIsGoneOnSave()
    {
        // Arrange
        RegisterHttpClient(putStatus: HttpStatusCode.NotFound);
        IRenderedComponent<EditAthletePage> cut = _context.Render<EditAthletePage>(
            p => p.Add(c => c.Slug, "test-athlete"));
        cut.WaitForElement("form");
        cut.Find("#first-name").Input("Jón");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#athlete-form-error").TextContent.Trim().ShouldBe("Keppandi fannst ekki."));
        cut.Find("#first-name").GetAttribute("value").ShouldBe("Jón");
        cut.Find(".save-bar-status").TextContent.Trim().ShouldBe("Óvistaðar breytingar");
    }

    public void Dispose()
    {
        _handler?.Dispose();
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
    private void RegisterHttpClient(bool delay = false, HttpStatusCode putStatus = HttpStatusCode.NoContent, string? club = "Þór")
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new(delay, putStatus, club);
        HttpClient httpClient = new(_handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
        RegisterImageConfiguration();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullAthleteHttpClient()
    {
        NullAthleteHttpMessageHandler handler = new();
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

    private sealed class EditAthletePageMockHandler(bool delay, HttpStatusCode putStatus, string? club) : HttpMessageHandler
    {
        private static readonly List<CountrySummary> DefaultCountries =
        [
            new("ISL", "Iceland"),
        ];

        private readonly AthleteEditDetails _athlete = new(
            FirstName: "Jon",
            LastName: "Jonsson",
            DateOfBirth: new DateOnly(1990, 1, 1),
            Gender: "M",
            CountryCode: "ISL",
            Club: club);

        internal string? PutBody { get; private set; }

        internal List<string> RequestedPaths { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedPaths.Add(request.RequestUri?.AbsolutePath ?? string.Empty);

            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (request.Method == HttpMethod.Put)
            {
                PutBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(putStatus);
            }

            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.StartsWith("/countries", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(DefaultCountries),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(_athlete),
            };
        }
    }

    private sealed class NullAthleteHttpMessageHandler : HttpMessageHandler
    {
        private static readonly List<CountrySummary> DefaultCountries = [new("ISL", "Iceland")];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.StartsWith("/countries", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(DefaultCountries),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
