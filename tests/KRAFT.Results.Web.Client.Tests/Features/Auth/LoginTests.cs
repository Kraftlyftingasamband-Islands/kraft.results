using System.Net;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class LoginTests : IDisposable
{
    private static readonly Uri ApiBaseAddress = new("https://api.example.test/");

    private readonly BunitContext _context = new();

    public LoginTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddAuthServices();
    }

    private BunitNavigationManager NavigationManager => _context.Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void ShowsLoginHeadingAndSubmitButton()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Innskráning");
        cut.Find("button[type='submit']").TextContent.Trim().ShouldBe("Skrá inn");
    }

    [Fact]
    public void LabelsLoginFieldAsUsernameOrEmail()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        cut.Find("label[for='username']").TextContent.ShouldBe("Notandanafn eða tölvupóstfang");
    }

    [Fact]
    public void ShowsUnlitLightsBesideTheForm()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        cut.FindAll(".login-panel .referee-light--off").Count.ShouldBe(3);
    }

    [Fact]
    public void LoggedOutReason_ShowsLoggedOutMessage()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login?reason=logged-out");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        cut.Find("p.success-message[role='status']").TextContent
            .ShouldBe("Þú hefur verið skráð(ur) út");
    }

    [Fact]
    public void PasswordChangedReason_ShowsPasswordChangedMessage()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login?reason=password-changed");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        cut.Find("p.success-message[role='status']").TextContent
            .ShouldBe("Lykilorði hefur verið breytt. Skráðu þig inn með nýja lykilorðinu.");
    }

    [Fact]
    public async Task SuccessfulLogin_TurnsLightsWhiteAndNavigatesToReturnUrl()
    {
        // Arrange
        string token = TestJwt.ExpiringAt(new DateTimeOffset(2026, 1, 1, 1, 0, 0, TimeSpan.Zero));
        UseApi(() => new StubJsonResponseHandler<AuthenticatedResponse>(new AuthenticatedResponse(token, "refresh")));
        NavigationManager.NavigateTo("/login?returnUrl=%2Fmeets");
        IRenderedComponent<Login> cut = _context.Render<Login>();
        await cut.Find("#username").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "admin" });
        await cut.Find("#password").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "right" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => NavigationManager.Uri.ShouldBe(NavigationManager.BaseUri + "meets"));
        cut.FindAll(".login-panel .referee-light--white").Count.ShouldBe(3);
    }

    [Fact]
    public async Task WrongCredentials_LeavesLightsUnlit()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login");
        IRenderedComponent<Login> cut = _context.Render<Login>();
        await cut.Find("#username").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "admin" });
        await cut.Find("#password").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "wrong" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("#login-error"));
        cut.FindAll(".login-panel .referee-light--off").Count.ShouldBe(3);
    }

    [Fact]
    public void SessionExpiredReason_ShowsSessionExpiredMessage()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login?reason=session-expired&returnUrl=%2Fmeets%2Fhaustmot-2026%2Fresults");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        cut.Find("p.success-message[role='status']").TextContent
            .ShouldBe("Innskráningin þín er útrunnin. Skráðu þig inn aftur.");
    }

    [Fact]
    public async Task WrongCredentials_ShowsErrorAndDoesNotNavigate()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login");
        IRenderedComponent<Login> cut = _context.Render<Login>();
        await cut.Find("#username").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "admin" });
        await cut.Find("#password").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "wrong" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("#login-error").TextContent.ShouldContain("Rangt notandanafn eða lykilorð."));
        NavigationManager.Uri.ShouldBe(NavigationManager.BaseUri + "login");
    }

    [Fact]
    public async Task TooManyAttempts_ShowsTryAgainInAMinute()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.TooManyRequests));
        NavigationManager.NavigateTo("/login");
        IRenderedComponent<Login> cut = _context.Render<Login>();
        await cut.Find("#username").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "admin" });
        await cut.Find("#password").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "wrong" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("#login-error").TextContent.ShouldContain("Of margar tilraunir. Reyndu aftur eftir eina mínútu."));
    }

    [Fact]
    public void LinksToRegistrationWithReturnUrl()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login?returnUrl=%2Fathletes%2Fjon%3Ftab%3D1");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        AngleSharp.Dom.IElement line = cut.Find(".login-links p");
        line.TextContent.ShouldBe("Ertu ekki með aðgang? Stofna aðgang");
        line.QuerySelector("a")!.GetAttribute("href").ShouldBe("/register?returnUrl=%2Fathletes%2Fjon%3Ftab%3D1");
    }

    [Fact]
    public void LinksToRegistrationWithoutQuery_WhenNoReturnUrl()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        cut.Find(".login-links a").GetAttribute("href").ShouldBe("/register");
    }

    [Fact]
    public void TellsVisitorsWhoForgotTheirPasswordToContactKraft()
    {
        // Arrange
        UseApi(() => new StubResponseHandler(HttpStatusCode.Unauthorized));
        NavigationManager.NavigateTo("/login");

        // Act
        IRenderedComponent<Login> cut = _context.Render<Login>();

        // Assert
        AngleSharp.Dom.IElement line = cut.FindAll(".login-links p")[^1];
        line.TextContent.ShouldBe("Gleymt lykilorð? Hafðu samband við KRAFT.");
        line.QuerySelector("a").ShouldBeNull();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private void UseApi(Func<HttpMessageHandler> createApiHandler)
    {
        _context.Services.AddScoped(services => new HttpClient(new AuthorizationMessageHandler(
            services.GetRequiredService<TokenStorageService>(),
            services.GetRequiredService<JwtAuthenticationStateProvider>(),
            services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>(),
            ApiBaseAddress)
        {
            InnerHandler = createApiHandler(),
        })
        {
            BaseAddress = ApiBaseAddress,
        });
    }
}
