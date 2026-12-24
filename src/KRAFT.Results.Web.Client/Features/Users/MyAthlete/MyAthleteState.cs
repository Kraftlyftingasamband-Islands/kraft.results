using System.Net.Http.Json;

using KRAFT.Results.Contracts.Users;

using Microsoft.AspNetCore.Components.Authorization;

namespace KRAFT.Results.Web.Client.Features.Users.MyAthlete;

/// <summary>
/// The signed-in user's own athlete, shared by the menu, the top bar and the athlete page so that
/// linking or unlinking on one updates the others.
/// </summary>
public sealed class MyAthleteState : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly AuthenticationStateProvider _authStateProvider;
    private Task? _loading;

    public MyAthleteState(HttpClient httpClient, AuthenticationStateProvider authStateProvider)
    {
        _httpClient = httpClient;
        _authStateProvider = authStateProvider;
        _authStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public event EventHandler? Changed;

    public CurrentUserAthlete? Athlete { get; private set; }

    public Task EnsureLoadedAsync() => _loading ??= LoadAsync();

    public Task RefreshAsync() => _loading = LoadAsync();

    public void Dispose() => _authStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;

    private async Task LoadAsync()
    {
        CurrentUserAthlete? athlete = null;

        try
        {
            AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();

            if (state.User.Identity?.IsAuthenticated == true)
            {
                HttpResponseMessage response = await _httpClient.GetAsync(new Uri("/users/me", UriKind.Relative));

                if (response.IsSuccessStatusCode)
                {
                    CurrentUser? me = await response.Content.ReadFromJsonAsync<CurrentUser>();
                    athlete = me?.Athlete;
                }
            }
        }
        catch (HttpRequestException)
        {
            // Without the answer the menu simply has no "Mín síða" link.
        }

        if (athlete != Athlete)
        {
            Athlete = athlete;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> task) => _ = RefreshAsync();
}
