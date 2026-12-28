using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Athletes;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class KennitalaCardTests : IDisposable
{
    private const string Slug = "sigridur-jonsdottir";
    private const string Saved = "150394-2389";

    private static readonly AthleteDetails Athlete = new(
        Slug: Slug,
        Name: "Sigríður Jónsdóttir",
        YearOfBirth: 1994,
        Club: "Stjarnan",
        ClubSlug: "stjarnan",
        ClubShortTitle: "STJ",
        ClubLogoImageFilename: null,
        ProfileImageFilename: null,
        AgeCategory: "Opinn flokkur",
        LatestWeightCategory: "-69");

    private readonly BunitContext _context = new();
    private KennitalaFlowHandler? _handler;

    [Fact]
    public void ShowsEmptyCardWithRegisterButton_ToLinkedUser()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, kennitala: null);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-card .claim-row-title").TextContent.ShouldBe("Kennitala"));
        cut.Find(".kennitala-card .claim-row-meta").TextContent
            .ShouldBe("Ekki skráð. Þú þarft hana til að skrá þig á mót. Aðeins KRAFT og stjórnendur félagsins sjá hana.");
        cut.Find(".kennitala-card button").TextContent.ShouldBe("Skrá kennitölu");
    }

    [Fact]
    public void ShowsSavedKennitalaWithoutChangeButton_ToLinkedUser()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, kennitala: Saved);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-card .kennitala-value").TextContent.ShouldBe(Saved));
        cut.FindAll(".kennitala-card button").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsSavedKennitalaWithChangeButton_ToGlobalAdmin()
    {
        // Arrange
        Register(AthleteClaimState.NotOffered, isAdmin: true, kennitala: Saved);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-card .kennitala-value").TextContent.ShouldBe(Saved));
        cut.Find(".kennitala-card button").TextContent.ShouldBe("Breyta");
    }

    [Fact]
    public void OffersRemoval_WhenGlobalAdminEditsSavedKennitala()
    {
        // Arrange
        Register(AthleteClaimState.NotOffered, isAdmin: true, kennitala: Saved);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-dialog-remove").TextContent.ShouldBe("Fjarlægja"));
    }

    [Fact]
    public void OffersNoRemoval_WhenNoKennitalaIsSaved()
    {
        // Arrange
        Register(AthleteClaimState.NotOffered, isAdmin: true, kennitala: null);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-dialog"));
        cut.FindAll(".kennitala-dialog-remove").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoCardAndAsksNothing_WhenSignedInUserIsNotLinked()
    {
        // Arrange
        Register(AthleteClaimState.NotOffered, isAdmin: false, kennitala: null);

        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => _handler!.RequestedPaths.ShouldContain($"/athletes/{Slug}/claim"));
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldContain("Sigríður"));
        cut.FindAll(".kennitala-card").ShouldBeEmpty();
        _handler!.RequestedPaths.ShouldNotContain($"/athletes/{Slug}/kennitala");
    }

    [Fact]
    public void ShowsSavedKennitala_AfterSaving()
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, kennitala: null);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".kennitala-input"));

        // Act
        cut.Find(".kennitala-input").Input("1503942389");
        cut.Find(".kennitala-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-card .kennitala-value").TextContent.ShouldBe(Saved));
        _handler!.SavedValues.ShouldBe(["1503942389"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, ErrorCodes.KennitalaTaken, "Þessi kennitala er þegar skráð. Hafðu samband við KRAFT.")]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.KennitalaDateOfBirthMismatch, "Kennitalan passar ekki við fæðingardaginn. Hafðu samband við KRAFT.")]
    [InlineData(HttpStatusCode.BadRequest, ErrorCodes.KennitalaInvalid, "Þetta er ekki gild kennitala. Hún er tíu tölustafir og byrjar á fæðingardeginum.")]
    [InlineData(HttpStatusCode.Forbidden, ErrorCodes.KennitalaForbidden, "Keppandinn er nú í öðru félagi. Aðeins KRAFT, keppandinn sjálfur og núverandi félag geta skráð kennitöluna.")]
    [InlineData(HttpStatusCode.Forbidden, ErrorCodes.KennitalaOnlyGlobalAdminChanges, "Aðeins KRAFT getur breytt skráðri kennitölu.")]
    public void ShowsRefusalInDialog_WhenSaveIsRefused(HttpStatusCode status, string code, string message)
    {
        // Arrange
        Register(AthleteClaimState.Mine, isAdmin: false, kennitala: null);
        _handler!.RefuseWith(status, code);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".kennitala-input"));

        // Act
        cut.Find(".kennitala-input").Input("1503942389");
        cut.Find(".kennitala-dialog form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-dialog-error").TextContent.ShouldBe(message));
        cut.Find(".kennitala-card .claim-row-meta").TextContent.ShouldStartWith("Ekki skráð.");
    }

    [Fact]
    public void RemovesKennitala_WhenGlobalAdminRemovesIt()
    {
        // Arrange
        Register(AthleteClaimState.NotOffered, isAdmin: true, kennitala: Saved);
        IRenderedComponent<AthleteDetailsPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".kennitala-dialog-remove"));

        // Act
        cut.Find(".kennitala-dialog-remove").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".kennitala-card button").TextContent.ShouldBe("Skrá kennitölu"));
        _handler!.SavedValues.ShouldBe([null]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private IRenderedComponent<AthleteDetailsPage> Render() =>
        _context.Render<AthleteDetailsPage>(parameters => parameters.Add(p => p.Slug, Slug));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(AthleteClaimState state, bool isAdmin, string? kennitala)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new KennitalaFlowHandler(state, kennitala);
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com" })
            .Build());
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddScoped<WaitingRequestsState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();
        authorization.SetAuthorized("sigga");

        if (isAdmin)
        {
            authorization.SetRoles("Admin");
        }
    }

    private sealed class KennitalaFlowHandler(AthleteClaimState state, string? kennitala) : HttpMessageHandler
    {
        private readonly List<string> _requestedPaths = [];
        private readonly List<string?> _savedValues = [];
        private string? _kennitala = kennitala;
        private (HttpStatusCode Status, string Code)? _refusal;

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

        internal IReadOnlyList<string?> SavedValues
        {
            get
            {
                lock (_requestedPaths)
                {
                    return [.. _savedValues];
                }
            }
        }

        internal void RefuseWith(HttpStatusCode status, string code) => _refusal = (status, code);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;

            lock (_requestedPaths)
            {
                _requestedPaths.Add(path);
            }

            if (request.Method == HttpMethod.Put && path.EndsWith("/kennitala", StringComparison.Ordinal))
            {
                return await SaveAsync(request, cancellationToken);
            }

            return (request.Method.Method, path) switch
            {
                ("GET", "/users/me/nominations") => Ok(Array.Empty<object>()),
                ("GET", "/users/me/nominations/requestable") => Ok(Array.Empty<object>()),
                ("GET", "/users/me") => Ok(new CurrentUser(null, null, null)),
                (_, _) when path.EndsWith("/kennitala", StringComparison.Ordinal) => Ok(new AthleteKennitala(_kennitala)),
                (_, _) when path.EndsWith("/claim", StringComparison.Ordinal) => Ok(state),
                (_, _) when path.EndsWith("/records", StringComparison.Ordinal)
                    || path.EndsWith("/personalbests", StringComparison.Ordinal)
                    || path.EndsWith("/participations", StringComparison.Ordinal)
                    || path.EndsWith("/clubhistory", StringComparison.Ordinal)
                    || path.EndsWith("/entries", StringComparison.Ordinal)
                    || path.EndsWith("/options", StringComparison.Ordinal) => Ok(Array.Empty<object>()),
                _ => Ok(Athlete),
            };
        }

        private static HttpResponseMessage Ok<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        private async Task<HttpResponseMessage> SaveAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            SetAthleteKennitalaCommand? command = await request.Content!.ReadFromJsonAsync<SetAthleteKennitalaCommand>(cancellationToken);

            lock (_requestedPaths)
            {
                _savedValues.Add(command!.Kennitala);
            }

            if (_refusal is (HttpStatusCode.Forbidden, string forbiddenCode))
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = KennitalaProblem.Forbidden(forbiddenCode) };
            }

            if (_refusal is (HttpStatusCode status, string code))
            {
                return new HttpResponseMessage(status) { Content = JsonContent.Create(new ErrorResponse(code, "Refused.")) };
            }

            _kennitala = command.Kennitala is null ? null : Saved;
            return Ok(new AthleteKennitala(_kennitala));
        }
    }
}
