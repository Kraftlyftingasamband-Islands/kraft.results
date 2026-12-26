using System.Net;

using Bunit;

using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class LoginRenewalTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _timeProvider = new();
    private readonly StubResponseHandler _api = new(HttpStatusCode.ServiceUnavailable);

    public LoginRenewalTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(_timeProvider);
        _context.Services.AddScoped<TokenStorageService>();
        _context.Services.AddScoped<JwtAuthenticationStateProvider>();
        _context.Services.AddScoped<TokenRenewal>();
        _context.Services.AddScoped(_ => new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") });
    }

    [Fact]
    public async Task SchedulesRenewalOfTheStoredToken_WhenThePageBecomesInteractive()
    {
        // Arrange
        TokenStorageService tokenStorage = _context.Services.GetRequiredService<TokenStorageService>();
        await tokenStorage.SetTokenAsync(TestJwt.ExpiringAt(_timeProvider.GetUtcNow().AddMinutes(60)));

        // Act
        _context.Render<LoginRenewal>();

        // Assert
        _timeProvider.ActiveTimerCount.ShouldBe(1);
    }

    public void Dispose()
    {
        _context.Dispose();
        _api.Dispose();
    }
}
