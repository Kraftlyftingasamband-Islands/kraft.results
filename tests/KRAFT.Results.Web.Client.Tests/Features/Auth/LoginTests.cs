using System.Net;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class LoginTests : IDisposable
{
    private static readonly Uri ApiBaseAddress = new("https://api.example.test/");

    private readonly BunitContext _context = new();
    private readonly BunitNavigationManager _navigationManager;

    public LoginTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddAuthServices();
        _context.Services.AddScoped(services => new HttpClient(new AuthorizationMessageHandler(
            services.GetRequiredService<TokenStorageService>(),
            services.GetRequiredService<JwtAuthenticationStateProvider>(),
            services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>(),
            ApiBaseAddress)
        {
            InnerHandler = new StubResponseHandler(HttpStatusCode.Unauthorized),
        })
        {
            BaseAddress = ApiBaseAddress,
        });
        _navigationManager = _context.Services.GetRequiredService<BunitNavigationManager>();
    }

    [Fact]
    public void SessionExpiredReason_ShowsSessionExpiredMessage()
    {
        // Arrange
        _navigationManager.NavigateTo("/login?reason=session-expired&returnUrl=%2Fmeets%2Fhaustmot-2026%2Fresults");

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
        _navigationManager.NavigateTo("/login");
        IRenderedComponent<Login> cut = _context.Render<Login>();
        await cut.Find("#username").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "admin" });
        await cut.Find("#password").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "wrong" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("#login-error").TextContent.ShouldContain("Rangt notandanafn eða lykilorð."));
        _navigationManager.Uri.ShouldBe(_navigationManager.BaseUri + "login");
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
