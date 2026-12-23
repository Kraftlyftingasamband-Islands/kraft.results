using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class LogoutTests : IDisposable
{
    private readonly BunitContext _context = new();

    public LogoutTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddAuthServices();
    }

    [Fact]
    public void NavigatesToLoginWithLoggedOutReason()
    {
        // Arrange
        BunitNavigationManager navigationManager = _context.Services.GetRequiredService<BunitNavigationManager>();
        navigationManager.NavigateTo("/logout");

        // Act
        _context.Render<Logout>();

        // Assert
        navigationManager.Uri.ShouldBe(navigationManager.BaseUri + "login?reason=logged-out");
    }

    [Fact]
    public void HeadingNamesTheLogout()
    {
        // Arrange & Act
        IRenderedComponent<Logout> cut = _context.Render<Logout>();

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Útskráning");
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}
