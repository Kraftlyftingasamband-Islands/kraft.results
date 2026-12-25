using System.Net;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class AuthorizationMessageHandlerTests : IDisposable
{
    private const string SessionExpiredLogin = "/login?reason=session-expired&returnUrl=%2Fmeets%2Fhaustmot-2026%2Fresults";

    private static readonly Uri ApiBaseAddress = new("https://api.example.test/");

    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _timeProvider = new();
    private readonly BunitNavigationManager _navigationManager;
    private readonly TokenStorageService _tokenStorage;
    private readonly JwtAuthenticationStateProvider _authStateProvider;
    private readonly AuthorizationMessageHandler _handler;

    public AuthorizationMessageHandlerTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _navigationManager = _context.Services.GetRequiredService<BunitNavigationManager>();
        _navigationManager.NavigateTo("/meets/haustmot-2026/results");
        _tokenStorage = new TokenStorageService(_context.JSInterop.JSRuntime);
        _authStateProvider = new JwtAuthenticationStateProvider(_tokenStorage, _timeProvider);
        _handler = new AuthorizationMessageHandler(_tokenStorage, _authStateProvider, _navigationManager, ApiBaseAddress);
    }

    [Fact]
    public async Task Unauthorized_FromApi_NavigatesToLoginWithReasonAndReturnUrl()
    {
        // Arrange
        await SignInAsync();
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);

        // Act
        using HttpResponseMessage response = await client.PutAsync("/meets/1/participants/2/attempts/0/1", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _navigationManager.Uri.ShouldBe(_navigationManager.BaseUri + SessionExpiredLogin.TrimStart('/'));
    }

    [Fact]
    public async Task Unauthorized_FromApi_SignsTheUserOut()
    {
        // Arrange
        await SignInAsync();
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);

        // Act
        using HttpResponseMessage response = await client.PutAsync("/meets/1/participants/2/body-weight", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();
        state.User.Identity?.IsAuthenticated.ShouldBe(false);
        (await _tokenStorage.GetTokenAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task Unauthorized_WithoutToken_StillNavigatesToLogin()
    {
        // Arrange
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);

        // Act
        using HttpResponseMessage response = await client.DeleteAsync("/meets/1/participants/2", Xunit.TestContext.Current.CancellationToken);

        // Assert
        _navigationManager.Uri.ShouldBe(_navigationManager.BaseUri + SessionExpiredLogin.TrimStart('/'));
    }

    [Fact]
    public async Task Unauthorized_FromLoginEndpoint_DoesNotNavigate()
    {
        // Arrange
        _navigationManager.NavigateTo("/login");
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);

        // Act
        using HttpResponseMessage response = await client.PostAsync("/users/login", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _navigationManager.Uri.ShouldBe(_navigationManager.BaseUri + "login");
    }

    [Fact]
    public async Task Unauthorized_FromAnotherHost_DoesNotNavigate()
    {
        // Arrange
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("https://images.example.test/photo.jpg"), Xunit.TestContext.Current.CancellationToken);

        // Assert
        _navigationManager.History.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Forbidden_FromApi_DoesNotNavigate()
    {
        // Arrange
        await SignInAsync();
        using HttpClient client = CreateClient(HttpStatusCode.Forbidden);

        // Act
        using HttpResponseMessage response = await client.DeleteAsync("/users/3", Xunit.TestContext.Current.CancellationToken);

        // Assert
        _navigationManager.History.Count.ShouldBe(1);
        (await _tokenStorage.GetTokenAsync()).ShouldNotBeNull();
    }

    [Fact]
    public async Task SeveralUnauthorized_InOneSession_NavigateOnce()
    {
        // Arrange
        await SignInAsync();
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);

        // Act
        using HttpResponseMessage first = await client.PutAsync("/meets/1/participants/2/attempts/0/1", null, Xunit.TestContext.Current.CancellationToken);
        using HttpResponseMessage second = await client.PutAsync("/meets/1/participants/2/attempts/0/2", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        _navigationManager.History.Count(entry => entry.Uri.StartsWith("/login", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task Unauthorized_AfterLoggingInAgain_NavigatesAgain()
    {
        // Arrange
        await SignInAsync();
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);
        using HttpResponseMessage first = await client.PutAsync("/meets/1/participants/2/attempts/0/1", null, Xunit.TestContext.Current.CancellationToken);
        _navigationManager.NavigateTo("/meets/haustmot-2026/results");
        await SignInAsync();

        // Act
        using HttpResponseMessage second = await client.PutAsync("/meets/1/participants/2/attempts/0/2", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        _navigationManager.History.Count(entry => entry.Uri.StartsWith("/login", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task Unauthorized_WhenJsInteropIsUnavailable_DoesNotNavigate()
    {
        // Arrange
        _context.JSInterop.SetupVoid("sessionStorage.removeItem", _ => true)
            .SetException(new InvalidOperationException("JavaScript interop calls cannot be issued at this time."));
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);

        // Act
        using HttpResponseMessage response = await client.PutAsync("/meets/1/participants/2/attempts/0/1", null, Xunit.TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _navigationManager.History.Count.ShouldBe(1);
    }

    public void Dispose()
    {
        _handler.Dispose();
        _context.Dispose();
    }

    [Fact]
    public async Task Unauthorized_OnRequestThatKeepsTheSession_NeitherSignsOutNorNavigates()
    {
        // Arrange
        await SignInAsync();
        using HttpClient client = CreateClient(HttpStatusCode.Unauthorized);
        using HttpRequestMessage request = KeepingTheSession("/users/me/waiting-requests/stream");

        // Act
        using HttpResponseMessage response = await client.SendAsync(request, Xunit.TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _navigationManager.Uri.ShouldBe(_navigationManager.BaseUri + "meets/haustmot-2026/results");
        (await _tokenStorage.GetTokenAsync()).ShouldNotBeNull();
        (await _authStateProvider.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated.ShouldBe(true);
    }

    [Fact]
    public async Task RequestThatKeepsTheSession_StillCarriesTheToken()
    {
        // Arrange
        await SignInAsync();
        using HttpClient client = CreateClient(HttpStatusCode.OK);
        using HttpRequestMessage request = KeepingTheSession("/users/me/waiting-requests/stream");

        // Act
        using HttpResponseMessage response = await client.SendAsync(request, Xunit.TestContext.Current.CancellationToken);

        // Assert
        request.Headers.Authorization?.Scheme.ShouldBe("Bearer");
        request.Headers.Authorization?.Parameter.ShouldBe(await _tokenStorage.GetTokenAsync());
    }

    private static HttpRequestMessage KeepingTheSession(string path)
    {
        HttpRequestMessage request = new(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Options.Set(AuthorizationMessageHandler.KeepSessionOnUnauthorized, true);
        return request;
    }

    private async Task SignInAsync()
    {
        string token = TestJwt.ExpiringAt(_timeProvider.GetUtcNow().AddMinutes(60));
        await _tokenStorage.SetTokenAsync(token);
        _authStateProvider.MarkUserAsAuthenticated(token);
    }

    private HttpClient CreateClient(HttpStatusCode statusCode)
    {
        _handler.InnerHandler = new StubResponseHandler(statusCode);

        return new HttpClient(_handler, disposeHandler: false) { BaseAddress = ApiBaseAddress };
    }
}
