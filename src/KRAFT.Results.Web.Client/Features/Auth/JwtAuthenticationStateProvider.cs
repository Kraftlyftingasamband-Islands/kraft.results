using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

namespace KRAFT.Results.Web.Client.Features.Auth;

public sealed class JwtAuthenticationStateProvider : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    // Claims a renewal changes without changing who the user is or what they may do.
    private static readonly string[] TimeClaims = ["exp", "iat", "nbf"];

    private readonly TokenStorageService _tokenStorage;
    private readonly TimeProvider _timeProvider;
    private string? _cachedToken;
    private AuthenticationState? _cachedState;

    public JwtAuthenticationStateProvider(TokenStorageService tokenStorage, TimeProvider timeProvider)
    {
        _tokenStorage = tokenStorage;
        _timeProvider = timeProvider;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        string? token = await _tokenStorage.GetTokenAsync();

        if (string.IsNullOrWhiteSpace(token))
        {
            return Anonymous;
        }

        if (token != _cachedToken || _cachedState is null)
        {
            _cachedState = BuildAuthenticationState(token);
            _cachedToken = token;
        }

        if (HasExpired(_cachedState))
        {
            _cachedToken = null;
            _cachedState = null;
            await _tokenStorage.RemoveTokenAsync();
            return Anonymous;
        }

        return _cachedState;
    }

    public void MarkUserAsAuthenticated(string token)
    {
        AuthenticationState authState = BuildAuthenticationState(token);
        _cachedToken = token;
        _cachedState = authState;
        NotifyAuthenticationStateChanged(Task.FromResult(authState));
    }

    // A renewal that changes nothing but the token's times is not an authentication-state change, so open pages are
    // not re-rendered and their fields keep their values and focus. A renewal that changes the roles is announced.
    public AuthenticationState MarkUserAsRenewed(string token)
    {
        AuthenticationState renewed = BuildAuthenticationState(token);
        AuthenticationState? current = _cachedState;
        _cachedToken = token;
        _cachedState = renewed;

        if (current is null || !SameUser(current, renewed))
        {
            NotifyAuthenticationStateChanged(Task.FromResult(renewed));
        }

        return renewed;
    }

    public void MarkUserAsLoggedOut()
    {
        _cachedToken = null;
        _cachedState = null;
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
    }

    private static AuthenticationState BuildAuthenticationState(string token)
    {
        IEnumerable<Claim> claims = JwtClaimParser.ParseClaimsFromJwt(token);
        ClaimsIdentity identity = new(claims, "jwt");

        return new AuthenticationState(new ClaimsPrincipal(identity));
    }

    private static bool SameUser(AuthenticationState current, AuthenticationState renewed) =>
        IdentityClaims(current).SequenceEqual(IdentityClaims(renewed));

    private static IEnumerable<(string Type, string Value)> IdentityClaims(AuthenticationState state) =>
        state.User.Claims
            .Where(c => !TimeClaims.Contains(c.Type))
            .Select(c => (c.Type, c.Value))
            .Order();

    private bool HasExpired(AuthenticationState state)
    {
        Claim? expClaim = state.User.FindFirst("exp");

        return expClaim is not null
            && long.TryParse(expClaim.Value, out long expUnix)
            && DateTimeOffset.FromUnixTimeSeconds(expUnix) <= _timeProvider.GetUtcNow();
    }
}
