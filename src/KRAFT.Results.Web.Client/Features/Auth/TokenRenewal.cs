using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts.Users;

using Microsoft.AspNetCore.Components.Authorization;

namespace KRAFT.Results.Web.Client.Features.Auth;

/// <summary>
/// Replaces the token of a signed-in user before it expires, so an open page is not signed out in the middle of
/// work. The server refuses a renewal 12 hours after the login or after a password change; the token then runs out
/// and the session-expired flow runs as it would without renewal (DOMAIN.md § User, "Login renewal").
/// </summary>
public sealed class TokenRenewal : IDisposable
{
    internal static readonly TimeSpan RenewBeforeExpiry = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

    private static readonly Uri RenewUri = new("users/renew", UriKind.Relative);

    private readonly HttpClient _httpClient;
    private readonly TokenStorageService _tokenStorage;
    private readonly JwtAuthenticationStateProvider _authStateProvider;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private ITimer? _timer;
    private DateTimeOffset _expiresAt;
    private int _generation;

    public TokenRenewal(
        HttpClient httpClient,
        TokenStorageService tokenStorage,
        JwtAuthenticationStateProvider authStateProvider,
        TimeProvider timeProvider)
    {
        _httpClient = httpClient;
        _tokenStorage = tokenStorage;
        _authStateProvider = authStateProvider;
        _timeProvider = timeProvider;
        _authStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    // The stored token can be read only once the page is interactive.
    public async Task StartAsync()
    {
        AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();
        Schedule(state);
    }

    public void Dispose()
    {
        _authStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        Stop();
    }

    private static DateTimeOffset? ExpiresAt(AuthenticationState state) =>
        state.User.Identity?.IsAuthenticated == true
        && long.TryParse(state.User.FindFirst("exp")?.Value, out long expUnix)
            ? DateTimeOffset.FromUnixTimeSeconds(expUnix)
            : null;

    private void OnAuthenticationStateChanged(Task<AuthenticationState> task)
    {
        if (task.IsCompletedSuccessfully)
        {
            Schedule(task.Result);
        }
        else
        {
            Stop();
        }
    }

    private void Schedule(AuthenticationState state)
    {
        if (ExpiresAt(state) is not DateTimeOffset expiresAt || expiresAt <= _timeProvider.GetUtcNow())
        {
            Stop();
            return;
        }

        lock (_lock)
        {
            ScheduleLocked(expiresAt, expiresAt - RenewBeforeExpiry);
        }
    }

    private void ScheduleLocked(DateTimeOffset expiresAt, DateTimeOffset renewAt)
    {
        _timer?.Dispose();
        int generation = ++_generation;
        _expiresAt = expiresAt;
        TimeSpan dueIn = renewAt - _timeProvider.GetUtcNow();
        _timer = _timeProvider.CreateTimer(
            OnRenewalDue,
            generation,
            dueIn < TimeSpan.Zero ? TimeSpan.Zero : dueIn,
            Timeout.InfiniteTimeSpan);
    }

    private void OnRenewalDue(object? generation) => _ = RenewAsync((int)generation!);

    private void Stop()
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
            _generation++;
        }
    }

    private async Task RenewAsync(int generation)
    {
        AuthenticatedResponse? renewed;

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Post, RenewUri);

            // A refusal leaves the current token to run out; the user is not signed out while it still works.
            request.Options.Set(AuthorizationMessageHandler.KeepSessionOnUnauthorized, true);
            using HttpResponseMessage response = await _httpClient.SendAsync(request, CancellationToken.None);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                StopIfCurrent(generation);
                return;
            }

            renewed = response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None)
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            renewed = null;
        }

        if (renewed is null)
        {
            RetryIfCurrent(generation);
            return;
        }

        if (Volatile.Read(ref _generation) != generation)
        {
            return;
        }

        await _tokenStorage.SetTokenAsync(renewed.AccessToken);
        Schedule(_authStateProvider.MarkUserAsRenewed(renewed.AccessToken));
    }

    private void StopIfCurrent(int generation)
    {
        if (Volatile.Read(ref _generation) == generation)
        {
            Stop();
        }
    }

    private void RetryIfCurrent(int generation)
    {
        lock (_lock)
        {
            if (_generation != generation)
            {
                return;
            }

            DateTimeOffset retryAt = _timeProvider.GetUtcNow() + RetryDelay;

            if (retryAt >= _expiresAt)
            {
                _timer?.Dispose();
                _timer = null;
                _generation++;
                return;
            }

            ScheduleLocked(_expiresAt, retryAt);
        }
    }
}
