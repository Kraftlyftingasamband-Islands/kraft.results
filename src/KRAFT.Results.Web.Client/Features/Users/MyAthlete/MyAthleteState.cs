using System.Net.Http.Json;

using KRAFT.Results.Contracts.Users;

using Microsoft.AspNetCore.Components.Authorization;

namespace KRAFT.Results.Web.Client.Features.Users.MyAthlete;

/// <summary>
/// The signed-in user's own athlete, their waiting claim and the club they administer, shared by the menu, the top bar,
/// the athlete page and "Mitt félag" so that a change on one updates the others.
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

    public CurrentUserClub? AdministeredClub { get; private set; }

    public CurrentUserClaim? WaitingClaim { get; private set; }

    public Task EnsureLoadedAsync() => _loading ??= LoadAsync();

    public Task RefreshAsync() => _loading = LoadAsync();

    public void Dispose() => _authStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;

    private async Task LoadAsync()
    {
        CurrentUserAthlete? athlete = null;
        CurrentUserClub? administeredClub = null;
        CurrentUserClaim? waitingClaim = null;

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
                    administeredClub = me?.AdministeredClub;
                    waitingClaim = me?.WaitingClaim;
                }
            }
        }
        catch (HttpRequestException)
        {
            // Without the answer the menu simply has no "Mín síða" or "Mitt félag" link.
        }

        if (athlete != Athlete || administeredClub != AdministeredClub || waitingClaim != WaitingClaim)
        {
            Athlete = athlete;
            AdministeredClub = administeredClub;
            WaitingClaim = waitingClaim;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> task) => _ = RefreshAsync();
}
