using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Auth;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Auth;

public sealed class TokenRenewalTests : IDisposable
{
    private const string PagePath = "/meets/haustmot-2026/results";

    private static readonly Uri ApiBaseAddress = new("https://api.example.test/");

    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _timeProvider = new();
    private readonly BunitNavigationManager _navigationManager;
    private readonly TokenStorageService _tokenStorage;
    private readonly JwtAuthenticationStateProvider _authStateProvider;
    private readonly RenewApi _api = new();
    private readonly AuthorizationMessageHandler _handler;
    private readonly HttpClient _httpClient;
    private readonly TokenRenewal _renewal;
    private int _authenticationStateChanges;

    public TokenRenewalTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _navigationManager = _context.Services.GetRequiredService<BunitNavigationManager>();
        _navigationManager.NavigateTo(PagePath);
        _tokenStorage = new TokenStorageService(_context.JSInterop.JSRuntime);
        _authStateProvider = new JwtAuthenticationStateProvider(_tokenStorage, _timeProvider);
        _handler = new AuthorizationMessageHandler(_tokenStorage, _authStateProvider, _navigationManager, ApiBaseAddress)
        {
            InnerHandler = _api,
        };
        _httpClient = new HttpClient(_handler, disposeHandler: false) { BaseAddress = ApiBaseAddress };
        _renewal = new TokenRenewal(_httpClient, _tokenStorage, _authStateProvider, _timeProvider);
    }

    [Fact]
    public async Task Renews_TenMinutesBeforeExpiry()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.FromMinutes(49));
        _api.Requests.ShouldBe(0);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(1));

        // Assert
        await WaitUntilAsync(() => _api.Requests == 1);
        _api.LastPath.ShouldBe("/users/renew");
        _api.LastMethod.ShouldBe(HttpMethod.Post);
    }

    [Fact]
    public async Task Renews_AtOnce_WhenUnderTenMinutesAreLeft()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(5));

        // Act
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.Zero);

        // Assert
        await WaitUntilAsync(() => _api.Requests == 1);
        _api.Requests.ShouldBe(1);
    }

    [Fact]
    public async Task SendsTheCurrentToken()
    {
        // Arrange
        string token = await StoreTokenAsync(TimeSpan.FromMinutes(60));
        await _renewal.StartAsync();

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Assert
        await WaitUntilAsync(() => _api.Requests == 1);
        _api.LastToken.ShouldBe(token);
    }

    [Fact]
    public async Task StoresTheRenewedTokenInSessionStorage()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        string renewed = _api.RenewWith(_timeProvider.GetUtcNow().AddMinutes(110), "Admin");
        await _renewal.StartAsync();

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Assert
        await WaitUntilRenewedAsync(renewed);
        _context.JSInterop.VerifyInvoke("sessionStorage.setItem", calledTimes: 2)[1].Arguments[1].ShouldBe(renewed);
    }

    [Fact]
    public async Task KeepsTheUserSignedInPastTheOldExpiry()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        string renewed = _api.RenewWith(_timeProvider.GetUtcNow().AddMinutes(110), "Admin");
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.FromMinutes(50));
        await WaitUntilRenewedAsync(renewed);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(20));
        AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();

        // Assert
        state.User.Identity?.IsAuthenticated.ShouldBe(true);
    }

    [Fact]
    public async Task DoesNotChangeTheAuthenticationState_WhenTheRolesAreUnchanged()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        string renewed = _api.RenewWith(_timeProvider.GetUtcNow().AddMinutes(110), "Admin");
        await _renewal.StartAsync();
        _authStateProvider.AuthenticationStateChanged += _ => _authenticationStateChanges++;

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Assert
        await WaitUntilRenewedAsync(renewed);
        _authenticationStateChanges.ShouldBe(0);
    }

    [Fact]
    public async Task ChangesTheAuthenticationState_WhenTheRolesChanged()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        _api.RenewWith(_timeProvider.GetUtcNow().AddMinutes(110), "Member");
        await _renewal.StartAsync();
        TaskCompletionSource<AuthenticationState> changed = new();
        _authStateProvider.AuthenticationStateChanged += async task => changed.TrySetResult(await task);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Assert
        AuthenticationState state = await changed.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        state.User.FindAll("role").Select(c => c.Value).ShouldBe(["Member"]);
    }

    [Fact]
    public async Task RenewsAgain_TenMinutesBeforeTheRenewedTokenExpires()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        string renewed = _api.RenewWith(_timeProvider.GetUtcNow().AddMinutes(110), "Admin");
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.FromMinutes(50));
        await WaitUntilRenewedAsync(renewed);
        _timeProvider.Advance(TimeSpan.FromMinutes(49));
        _api.Requests.ShouldBe(1);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(1));

        // Assert
        await WaitUntilAsync(() => _api.Requests == 2);
        _api.Requests.ShouldBe(2);
    }

    [Fact]
    public async Task KeepsTheTokenAndThePage_WhenRenewalIsRefused()
    {
        // Arrange
        string token = await StoreTokenAsync(TimeSpan.FromMinutes(60));
        _api.Refuse();
        await _renewal.StartAsync();

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Assert
        await WaitUntilAsync(() => _api.Requests == 1);
        (await _tokenStorage.GetTokenAsync()).ShouldBe(token);
        _navigationManager.Uri.ShouldBe(_navigationManager.BaseUri + PagePath.TrimStart('/'));
        (await _authStateProvider.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated.ShouldBe(true);
    }

    [Fact]
    public async Task StopsRenewing_WhenRenewalIsRefused()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        _api.Refuse();
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.FromMinutes(50));
        await WaitUntilAsync(() => _api.Requests == 1);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(9));

        // Assert
        _timeProvider.ActiveTimerCount.ShouldBe(0);
        _api.Requests.ShouldBe(1);
    }

    [Fact]
    public async Task RetriesAfterAMinute_WhenTheServerFails()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        _api.Fail(HttpStatusCode.ServiceUnavailable);
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.FromMinutes(50));
        await WaitUntilAsync(() => _api.Requests == 1 && _timeProvider.ActiveTimerCount == 1);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(1));

        // Assert
        await WaitUntilAsync(() => _api.Requests == 2);
        _api.Requests.ShouldBe(2);
    }

    [Fact]
    public async Task RetriesAfterAMinute_WhenTheNetworkFails()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        _api.FailNetwork();
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.FromMinutes(50));
        await WaitUntilAsync(() => _api.Requests == 1 && _timeProvider.ActiveTimerCount == 1);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(1));

        // Assert
        await WaitUntilAsync(() => _api.Requests == 2);
        _api.Requests.ShouldBe(2);
    }

    [Fact]
    public async Task StopsRetrying_AtExpiry()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        _api.Fail(HttpStatusCode.InternalServerError);
        await _renewal.StartAsync();
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Act
        for (int minute = 1; minute <= 10; minute++)
        {
            await WaitUntilAsync(() => _api.Requests == minute && (minute == 10 || _timeProvider.ActiveTimerCount == 1));
            _timeProvider.Advance(TimeSpan.FromMinutes(1));
        }

        // Assert
        _api.Requests.ShouldBe(10);
        _timeProvider.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public async Task Renews_AfterSigningInOnThePage()
    {
        // Arrange
        await _renewal.StartAsync();
        string token = await StoreTokenAsync(TimeSpan.FromMinutes(60));

        // Act
        _authStateProvider.MarkUserAsAuthenticated(token);
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Assert
        await WaitUntilAsync(() => _api.Requests == 1);
        _api.Requests.ShouldBe(1);
    }

    [Fact]
    public async Task DoesNotRenew_AfterSigningOut()
    {
        // Arrange
        await StoreTokenAsync(TimeSpan.FromMinutes(60));
        await _renewal.StartAsync();

        // Act
        _authStateProvider.MarkUserAsLoggedOut();
        _timeProvider.Advance(TimeSpan.FromMinutes(50));

        // Assert
        _api.Requests.ShouldBe(0);
        _timeProvider.ActiveTimerCount.ShouldBe(0);
    }

    [Fact]
    public async Task DoesNothing_ForVisitor()
    {
        // Act
        await _renewal.StartAsync();

        // Assert
        _timeProvider.ActiveTimerCount.ShouldBe(0);
    }

    public void Dispose()
    {
        _renewal.Dispose();
        _httpClient.Dispose();
        _handler.Dispose();
        _api.Dispose();
        _context.Dispose();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));

        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
        }
    }

    // The next renewal is scheduled only after the renewed token is stored and the authentication state updated.
    private Task WaitUntilRenewedAsync(string renewed) =>
        WaitUntilAsync(() => _tokenStorage.GetTokenAsync().Result == renewed && _timeProvider.ActiveTimerCount == 1);

    private async Task<string> StoreTokenAsync(TimeSpan lifetime)
    {
        string token = TestJwt.ExpiringAt(_timeProvider.GetUtcNow().Add(lifetime));
        await _tokenStorage.SetTokenAsync(token);
        return token;
    }

    private sealed class RenewApi : HttpMessageHandler
    {
        private Func<HttpResponseMessage> _respond = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        private int _requests;

        public int Requests => Volatile.Read(ref _requests);

        public string? LastPath { get; private set; }

        public HttpMethod? LastMethod { get; private set; }

        public string? LastToken { get; private set; }

        public string RenewWith(DateTimeOffset expiresAt, string role)
        {
            string token = TestJwt.ExpiringAt(expiresAt, role);
            _respond = () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new AuthenticatedResponse(token, string.Empty)),
            };
            return token;
        }

        public void Refuse() => _respond = () => new HttpResponseMessage(HttpStatusCode.Unauthorized);

        public void Fail(HttpStatusCode statusCode) => _respond = () => new HttpResponseMessage(statusCode);

        public void FailNetwork() => _respond = () => throw new HttpRequestException("No connection");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastPath = request.RequestUri?.AbsolutePath;
            LastMethod = request.Method;
            LastToken = request.Headers.Authorization?.Parameter;

            try
            {
                return Task.FromResult(_respond());
            }
            finally
            {
                Interlocked.Increment(ref _requests);
            }
        }
    }
}
