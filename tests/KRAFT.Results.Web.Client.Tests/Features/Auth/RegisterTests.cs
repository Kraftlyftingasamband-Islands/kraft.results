using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class RegisterTests : IDisposable
{
    private static readonly Uri ApiBaseAddress = new("https://api.example.test/");
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly BunitContext _context = new();

    public RegisterTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddAuthServices();
    }

    private BunitNavigationManager NavigationManager => _context.Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void ShowsHeadingFieldsAndHints()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.OK));
        NavigationManager.NavigateTo("/register");

        // Act
        IRenderedComponent<Register> cut = _context.Render<Register>();

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Stofna aðgang");
        cut.FindAll("label.form-label").Select(l => l.TextContent)
            .ShouldBe(["Fornafn", "Eftirnafn", "Notandanafn", "Tölvupóstfang", "Lykilorð"]);
        cut.FindAll(".form-hint").Select(h => h.TextContent)
            .ShouldBe(["Má ekki innihalda @", "Að minnsta kosti 8 stafir"]);
        cut.Find("button[type='submit']").TextContent.Trim().ShouldBe("Stofna aðgang");
    }

    [Fact]
    public void LinksToLoginWithReturnUrl()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.OK));
        NavigationManager.NavigateTo("/register?returnUrl=%2Fathletes%2Fjon");

        // Act
        IRenderedComponent<Register> cut = _context.Render<Register>();

        // Assert
        AngleSharp.Dom.IElement line = cut.Find(".login-links p");
        line.TextContent.ShouldBe("Ertu með aðgang? Skrá inn");
        line.QuerySelector("a")!.GetAttribute("href").ShouldBe("/login?returnUrl=%2Fathletes%2Fjon");
    }

    [Fact]
    public void LinksToLoginWithoutQuery_WhenNoReturnUrl()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.OK));
        NavigationManager.NavigateTo("/register");

        // Act
        IRenderedComponent<Register> cut = _context.Render<Register>();

        // Assert
        cut.Find(".login-links a").GetAttribute("href").ShouldBe("/login");
    }

    [Fact]
    public async Task SignsInAndNavigatesToReturnUrl_WhenRegistrationSucceeds()
    {
        // Arrange
        string token = TestJwt.ExpiringAt(Now.AddHours(1));
        UseApi(() => new StubJsonResponseHandler<AuthenticatedResponse>(new AuthenticatedResponse(token, string.Empty)));
        NavigationManager.NavigateTo("/register?returnUrl=%2Fmeets");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => NavigationManager.Uri.ShouldBe(NavigationManager.BaseUri + "meets"));
        AuthenticationStateIsAuthenticated().ShouldBeTrue();
    }

    [Fact]
    public async Task SendsTheFormToTheRegisterEndpoint()
    {
        // Arrange
        RequestLog log = new();
        UseApi(() => new RecordingHandler(log));
        NavigationManager.NavigateTo("/register");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => log.Path.ShouldBe("/users/register"));
        log.Body.ShouldBe(new RegisterUserCommand("sigga", "Sigríður", "Jónsdóttir", "sigga@example.com", "long-enough"));
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("//evil.example", "/")]
    [InlineData("https://evil.example", "/")]
    [InlineData("/meets/haustmot", "/meets/haustmot")]
    public async Task NavigatesOnlyToLocalReturnUrl(string returnTarget, string expectedPath)
    {
        // Arrange
        string token = TestJwt.ExpiringAt(Now.AddHours(1));
        UseApi(() => new StubJsonResponseHandler<AuthenticatedResponse>(new AuthenticatedResponse(token, string.Empty)));
        NavigationManager.NavigateTo($"/register?returnUrl={Uri.EscapeDataString(returnTarget)}");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => new Uri(NavigationManager.Uri).AbsolutePath.ShouldBe(expectedPath));
        new Uri(NavigationManager.Uri).Host.ShouldBe(new Uri(NavigationManager.BaseUri).Host);
    }

    [Fact]
    public void RedirectsSignedInUserToReturnUrl()
    {
        // Arrange
        string token = TestJwt.ExpiringAt(Now.AddHours(1));
        _context.JSInterop.Setup<string?>("sessionStorage.getItem", _ => true).SetResult(token);
        UseApi(() => new StubResponseHandler(HttpStatusCode.OK));
        NavigationManager.NavigateTo("/register?returnUrl=%2Fmeets");

        // Act
        _context.Render<Register>();

        // Assert
        NavigationManager.Uri.ShouldBe(NavigationManager.BaseUri + "meets");
    }

    [Theory]
    [InlineData("#first-name", "Fornafn er nauðsynlegt.")]
    [InlineData("#last-name", "Eftirnafn er nauðsynlegt.")]
    [InlineData("#username", "Notandanafn er nauðsynlegt.")]
    [InlineData("#email", "Tölvupóstfang er nauðsynlegt.")]
    [InlineData("#password", "Lykilorð er nauðsynlegt.")]
    public async Task ShowsWhyAndSendsNothing_WhenFieldIsMissing(string field, string expectedMessage)
    {
        // Arrange
        RequestLog log = new();
        UseApi(() => new RecordingHandler(log));
        NavigationManager.NavigateTo("/register");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);
        await cut.Find(field).ChangeAsync(new ChangeEventArgs { Value = string.Empty });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.FindAll(".validation-message").Select(m => m.TextContent).ShouldBe([expectedMessage]);
        log.Path.ShouldBeNull();
    }

    [Fact]
    public async Task ShowsWhyAndSendsNothing_WhenUsernameContainsAt()
    {
        // Arrange
        RequestLog log = new();
        UseApi(() => new RecordingHandler(log));
        NavigationManager.NavigateTo("/register");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);
        await cut.Find("#username").ChangeAsync(new ChangeEventArgs { Value = "sigga@example.com" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.FindAll(".validation-message").Select(m => m.TextContent).ShouldBe(["Notandanafn má ekki innihalda @."]);
        log.Path.ShouldBeNull();
    }

    [Fact]
    public async Task ShowsWhyAndSendsNothing_WhenPasswordHasSevenCharacters()
    {
        // Arrange
        RequestLog log = new();
        UseApi(() => new RecordingHandler(log));
        NavigationManager.NavigateTo("/register");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);
        await cut.Find("#password").ChangeAsync(new ChangeEventArgs { Value = "1234567" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.FindAll(".validation-message").Select(m => m.TextContent).ShouldBe(["Lykilorð verður að vera a.m.k. 8 stafir."]);
        log.Path.ShouldBeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "Users.UserNameExists", "Notandanafn er þegar í notkun.")]
    [InlineData(HttpStatusCode.Conflict, "Users.EmailExists", "Tölvupóstfang er þegar í notkun.")]
    [InlineData(HttpStatusCode.BadRequest, "Users.UserNameContainsAt", "Notandanafn má ekki innihalda @.")]
    [InlineData(HttpStatusCode.BadRequest, "Password.TooShort", "Lykilorð verður að vera a.m.k. 8 stafir.")]
    [InlineData(HttpStatusCode.BadRequest, "Email.NoAtSymbol", "Villa kom upp. Reyndu aftur síðar.")]
    [InlineData(HttpStatusCode.InternalServerError, "Unexpected", "Villa kom upp. Reyndu aftur síðar.")]
    public async Task ShowsWhyAndStays_WhenApiRejectsRegistration(HttpStatusCode status, string code, string expectedMessage)
    {
        // Arrange
        UseApi(() => new StubErrorResponseHandler(status, code));
        NavigationManager.NavigateTo("/register");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("#register-error").TextContent.ShouldContain(expectedMessage));
        NavigationManager.Uri.ShouldBe(NavigationManager.BaseUri + "register");
    }

    [Fact]
    public async Task ShowsTryAgainInAnHour_WhenTooManyRegistrations()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.TooManyRequests));
        NavigationManager.NavigateTo("/register");
        IRenderedComponent<Register> cut = _context.Render<Register>();
        await FillAsync(cut);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("#register-error").TextContent
            .ShouldContain("Of margar tilraunir. Reyndu aftur eftir eina klukkustund."));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static async Task FillAsync(IRenderedComponent<Register> cut)
    {
        await cut.Find("#first-name").ChangeAsync(new ChangeEventArgs { Value = "Sigríður" });
        await cut.Find("#last-name").ChangeAsync(new ChangeEventArgs { Value = "Jónsdóttir" });
        await cut.Find("#username").ChangeAsync(new ChangeEventArgs { Value = "sigga" });
        await cut.Find("#email").ChangeAsync(new ChangeEventArgs { Value = "sigga@example.com" });
        await cut.Find("#password").ChangeAsync(new ChangeEventArgs { Value = "long-enough" });
    }

    private bool AuthenticationStateIsAuthenticated()
    {
        JwtAuthenticationStateProvider provider = _context.Services.GetRequiredService<JwtAuthenticationStateProvider>();
        return provider.GetAuthenticationStateAsync().GetAwaiter().GetResult().User.Identity?.IsAuthenticated == true;
    }

    private void UseApi(Func<HttpMessageHandler> createApiHandler)
    {
        _context.Services.AddScoped(services => new HttpClient(new AuthorizationMessageHandler(
            services.GetRequiredService<TokenStorageService>(),
            services.GetRequiredService<JwtAuthenticationStateProvider>(),
            services.GetRequiredService<NavigationManager>(),
            ApiBaseAddress)
        {
            InnerHandler = createApiHandler(),
        })
        {
            BaseAddress = ApiBaseAddress,
        });
    }

    private sealed class RequestLog
    {
        public string? Path { get; set; }

        public RegisterUserCommand? Body { get; set; }
    }

    private sealed class RecordingHandler(RequestLog log) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            log.Path = request.RequestUri!.AbsolutePath;
            log.Body = await request.Content!.ReadFromJsonAsync<RegisterUserCommand>(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }
    }
}
