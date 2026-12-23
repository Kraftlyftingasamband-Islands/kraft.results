using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

namespace KRAFT.Results.Web.Client.Features.Auth;

public sealed class JwtAuthenticationStateProvider : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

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

    private bool HasExpired(AuthenticationState state)
    {
        Claim? expClaim = state.User.FindFirst("exp");

        return expClaim is not null
            && long.TryParse(expClaim.Value, out long expUnix)
            && DateTimeOffset.FromUnixTimeSeconds(expUnix) <= _timeProvider.GetUtcNow();
    }
}
