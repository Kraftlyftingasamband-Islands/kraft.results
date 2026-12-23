using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Web.Client.Features.Athletes;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class CreateAthletePageTests : IDisposable
{
    private readonly BunitContext _context = new();
    private int _postCount;
    private string? _postBody;

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        RegisterHttpClient(delay: true);

        // Act
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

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
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void ShowsAthleteForm_WhenLoaded()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("form").ShouldNotBeNull();
        });
    }

    [Fact]
    public void PreviewsAthleteHeaderFromCurrentValues()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("#first-name"));

        // Act
        cut.Find("#first-name").Input("Kristín");
        cut.Find("#last-name").Input("Þórhallsdóttir");
        cut.Find("#date-of-birth").Change("1984-08-19");
        cut.Find("#team").Change("1");

        // Assert
        AngleSharp.Dom.IElement preview = cut.Find("#athlete-preview");
        preview.QuerySelector("h2")!.TextContent.ShouldBe("Kristín Þórhallsdóttir");
        preview.QuerySelector(".hero-tag--birth-year")!.TextContent.ShouldBe("f. 1984");
        preview.TextContent.ShouldContain("Þór");
        preview.QuerySelector("h1").ShouldBeNull();
        cut.FindAll("h1").Count.ShouldBe(1);
    }

    [Fact]
    public void PreviewsMissingName_WhenNameIsEmpty()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("#first-name"));

        // Assert
        cut.Find("#athlete-preview h2").TextContent.ShouldBe("Nafn vantar");
    }

    [Fact]
    public void ListsEffectsOfTheAthleteData()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            string[] lines = [.. cut.FindAll("#athlete-preview .effects-list li").Select(l => l.TextContent)];
            lines.ShouldBe(["Aðeins fæðingarárið sést á síðunni"]);
        });
    }

    [Fact]
    public void ShowsSaveBarWithCancelBeforeSave()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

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
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("#first-name"));
        cut.Find(".save-bar-status").TextContent.ShouldNotContain("Óvistaðar breytingar");

        // Act
        cut.Find("#first-name").Input("Kristín");

        // Assert
        cut.Find(".save-bar-status").TextContent.ShouldContain("Óvistaðar breytingar");
    }

    [Fact]
    public void TogglesPreviewOnPhone()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("#athlete-preview-toggle"));

        // Act
        cut.Find("#athlete-preview-toggle").Click();

        // Assert
        cut.Find("#athlete-preview-toggle").GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find("#athlete-preview").ClassList.ShouldContain("is-open");
    }

    [Fact]
    public void ShowsValidationMessages_WhenSubmittedEmpty()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("form"));

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.Find("#first-name-error").TextContent.ShouldContain("Fornafn er skylda");
        cut.Find("#date-of-birth-error").TextContent.ShouldContain("Fæðingardagur er skylda");
    }

    [Fact]
    public void StartsClubAtChooseClubPlaceholder()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement placeholder = cut.Find("#team option[value='0']");
            placeholder.TextContent.ShouldBe("-- Veldu félag --");
            cut.Find("#team").GetAttribute("value").ShouldBe("0");
        });
    }

    [Fact]
    public void MarksClubAsRequiredWithoutOptionalHint()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#team").GetAttribute("aria-required").ShouldBe("true");
            cut.FindAll("#team-hint").ShouldBeEmpty();
            cut.Find("form").TextContent.ShouldNotContain("Valfrjálst");
        });
    }

    [Fact]
    public void ShowsClubRequiredAndDoesNotSave_WhenSubmittedWithoutClub()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("#first-name"));
        cut.Find("#first-name").Input("Kristín");
        cut.Find("#last-name").Input("Þórhallsdóttir");
        cut.Find("#date-of-birth").Change("1984-08-19");
        cut.Find("#gender").Change("f");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.Find("#team-error").TextContent.ShouldContain("Vinsamlegast veldu félag");
        _postCount.ShouldBe(0);
    }

    [Fact]
    public void ClearsClubRequired_WhenClubIsChosen()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("form"));
        cut.Find("form").Submit();
        cut.Find("#team-error").TextContent.ShouldContain("Vinsamlegast veldu félag");

        // Act
        cut.Find("#team").Change("1");

        // Assert
        cut.Find("#team-error").TextContent.ShouldNotContain("Vinsamlegast veldu félag");
    }

    [Fact]
    public void PresetsClubStartDateToFirstOfJanuaryThisYear()
    {
        // Arrange
        RegisterHttpClient();

        // Act
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement input = cut.Find("#club-start-date");
            cut.Find("label[for='club-start-date']").TextContent.ShouldBe("Í félaginu frá");
            input.GetAttribute("value").ShouldBe($"{DateTime.Today.Year}-01-01");
            input.HasAttribute("max").ShouldBeFalse();
        });
    }

    [Fact]
    public void SendsChosenClubStartDate()
    {
        // Arrange
        RegisterHttpClient();
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("#first-name"));
        cut.Find("#first-name").Input("Kristín");
        cut.Find("#last-name").Input("Þórhallsdóttir");
        cut.Find("#date-of-birth").Change("1984-08-19");
        cut.Find("#gender").Change("f");
        cut.Find("#team").Change("1");
        cut.Find("#club-start-date").Change("2031-03-15");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _postBody.ShouldNotBeNull());
        _postBody!.ShouldContain("\"clubStartDate\":\"2031-03-15\"");
    }

    [Fact]
    public void ShowsErrorAndKeepsValues_WhenSaveFails()
    {
        // Arrange
        RegisterHttpClient(saveStatus: HttpStatusCode.InternalServerError);
        IRenderedComponent<CreateAthletePage> cut = _context.Render<CreateAthletePage>();
        cut.WaitForAssertion(() => cut.Find("#first-name"));
        cut.Find("#first-name").Input("Kristín");
        cut.Find("#last-name").Input("Þórhallsdóttir");
        cut.Find("#date-of-birth").Change("1984-08-19");
        cut.Find("#gender").Change("f");
        cut.Find("#team").Change("1");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#athlete-form-error").TextContent.ShouldContain("Villa kom upp"));
        cut.Find("#first-name").GetAttribute("value").ShouldBe("Kristín");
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
        CreateAthletePageMockHandler handler = new(delay, saveStatus, body =>
        {
            _postCount++;
            _postBody = body;
        });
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

    private sealed class CreateAthletePageMockHandler(bool delay, HttpStatusCode saveStatus, Action<string> onPost) : HttpMessageHandler
    {
        private static readonly List<CountrySummary> DefaultCountries =
        [
            new("ISL", "Iceland"),
        ];

        private static readonly List<ClubOption> DefaultClubs =
        [
            new(1, "Þór"),
        ];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            if (path.StartsWith("/countries", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(DefaultCountries),
                };
            }

            if (path.StartsWith("/teams/options", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(DefaultClubs),
                };
            }

            if (request.Method == HttpMethod.Post)
            {
                onPost(await request.Content!.ReadAsStringAsync(cancellationToken));
                return new HttpResponseMessage(saveStatus);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
