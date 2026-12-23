using Bunit;

using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.AspNetCore.Components.Authorization;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class JwtAuthenticationStateProviderTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _timeProvider = new();
    private readonly TokenStorageService _tokenStorage;
    private readonly JwtAuthenticationStateProvider _authStateProvider;

    public JwtAuthenticationStateProviderTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _tokenStorage = new TokenStorageService(_context.JSInterop.JSRuntime);
        _authStateProvider = new JwtAuthenticationStateProvider(_tokenStorage, _timeProvider);
    }

    [Fact]
    public async Task CachedState_BeforeExpiry_IsAuthenticated()
    {
        // Arrange
        await SignInAsync(TimeSpan.FromMinutes(60));
        _timeProvider.Advance(TimeSpan.FromMinutes(59));

        // Act
        AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();

        // Assert
        state.User.Identity?.IsAuthenticated.ShouldBe(true);
    }

    [Fact]
    public async Task CachedState_PastExpiry_IsAnonymous()
    {
        // Arrange
        await SignInAsync(TimeSpan.FromMinutes(60));
        _timeProvider.Advance(TimeSpan.FromMinutes(61));

        // Act
        AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();

        // Assert
        state.User.Identity?.IsAuthenticated.ShouldBe(false);
    }

    [Fact]
    public async Task CachedState_PastExpiry_RemovesTokenFromSessionStorage()
    {
        // Arrange
        await SignInAsync(TimeSpan.FromMinutes(60));
        _timeProvider.Advance(TimeSpan.FromMinutes(61));

        // Act
        await _authStateProvider.GetAuthenticationStateAsync();

        // Assert
        _context.JSInterop.VerifyInvoke("sessionStorage.removeItem");
        (await _tokenStorage.GetTokenAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task StoredToken_PastExpiry_IsAnonymousAndRemoved()
    {
        // Arrange
        string token = TestJwt.ExpiringAt(_timeProvider.GetUtcNow().AddMinutes(-1));
        await _tokenStorage.SetTokenAsync(token);

        // Act
        AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();

        // Assert
        state.User.Identity?.IsAuthenticated.ShouldBe(false);
        _context.JSInterop.VerifyInvoke("sessionStorage.removeItem");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private async Task SignInAsync(TimeSpan lifetime)
    {
        string token = TestJwt.ExpiringAt(_timeProvider.GetUtcNow().Add(lifetime));
        await _tokenStorage.SetTokenAsync(token);
        _authStateProvider.MarkUserAsAuthenticated(token);
    }
}
