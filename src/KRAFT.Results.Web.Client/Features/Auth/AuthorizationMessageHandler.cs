using System.Net;
using System.Net.Http.Headers;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace KRAFT.Results.Web.Client.Features.Auth;

public sealed class AuthorizationMessageHandler : DelegatingHandler
{
    // Set on a background request, such as the waiting-requests stream, whose 401 must not sign the user out or
    // leave the page they are working on.
    public static readonly HttpRequestOptionsKey<bool> KeepSessionOnUnauthorized = new(nameof(KeepSessionOnUnauthorized));

    private readonly TokenStorageService _tokenStorage;
    private readonly JwtAuthenticationStateProvider _authStateProvider;
    private readonly NavigationManager _navigationManager;
    private readonly Uri _allowedBaseUri;
    private readonly Uri _loginUri;
    private int _sessionExpiredHandled;

    public AuthorizationMessageHandler(
        TokenStorageService tokenStorage,
        JwtAuthenticationStateProvider authStateProvider,
        NavigationManager navigationManager,
        Uri allowedBaseUri)
    {
        _tokenStorage = tokenStorage;
        _authStateProvider = authStateProvider;
        _navigationManager = navigationManager;
        _allowedBaseUri = allowedBaseUri;
        _loginUri = new Uri(allowedBaseUri, "users/login");
        _authStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        bool targetsApi = request.RequestUri is not null &&
            request.RequestUri.AbsoluteUri.StartsWith(_allowedBaseUri.AbsoluteUri, StringComparison.OrdinalIgnoreCase);

        if (targetsApi)
        {
            string? token = await _tokenStorage.GetTokenAsync();

            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        }

        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);

        if (targetsApi
            && response.StatusCode == HttpStatusCode.Unauthorized
            && !IsLoginRequest(request.RequestUri!)
            && !KeepsSession(request))
        {
            await HandleSessionExpiredAsync();
        }

        return response;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _authStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        }

        base.Dispose(disposing);
    }

    private static bool KeepsSession(HttpRequestMessage request) =>
        request.Options.TryGetValue(KeepSessionOnUnauthorized, out bool keep) && keep;

    // A 401 from the login endpoint means wrong credentials, not an expired session.
    private bool IsLoginRequest(Uri requestUri) =>
        string.Equals(
            requestUri.GetLeftPart(UriPartial.Path).TrimEnd('/'),
            _loginUri.AbsoluteUri,
            StringComparison.OrdinalIgnoreCase);

    private async Task HandleSessionExpiredAsync()
    {
        // Several saves can fail at once; only the first one signs out and redirects.
        if (Interlocked.Exchange(ref _sessionExpiredHandled, 1) == 1)
        {
            return;
        }

        // Without JS interop (static prerender) there is no interactive page to redirect.
        if (!await _tokenStorage.RemoveTokenAsync())
        {
            Interlocked.Exchange(ref _sessionExpiredHandled, 0);
            return;
        }

        string returnUrl = $"/{_navigationManager.ToBaseRelativePath(_navigationManager.Uri)}";

        _authStateProvider.MarkUserAsLoggedOut();
        _navigationManager.NavigateTo("/login?reason=session-expired&returnUrl=" + Uri.EscapeDataString(returnUrl));
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> task)
    {
        if (task.IsCompletedSuccessfully && task.Result.User.Identity?.IsAuthenticated == true)
        {
            Interlocked.Exchange(ref _sessionExpiredHandled, 0);
        }
    }
}
