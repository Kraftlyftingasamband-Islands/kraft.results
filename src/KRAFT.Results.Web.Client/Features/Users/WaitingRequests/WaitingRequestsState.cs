using System.Net.Http.Json;
using System.Text.Json;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;

namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

/// <summary>
/// The numbers of requests waiting on the signed-in admin, shared by the menu and the front page. Only a club admin
/// or a global admin asks for them; they are read again on every page opened and after every answer.
/// </summary>
public sealed class WaitingRequestsState : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly MyAthleteState _myAthleteState;
    private readonly NavigationManager _navigationManager;
    private Task? _loading;
    private int _version;

    public WaitingRequestsState(
        HttpClient httpClient,
        AuthenticationStateProvider authStateProvider,
        MyAthleteState myAthleteState,
        NavigationManager navigationManager)
    {
        _httpClient = httpClient;
        _authStateProvider = authStateProvider;
        _myAthleteState = myAthleteState;
        _navigationManager = navigationManager;
        _authStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
        _navigationManager.LocationChanged += OnLocationChanged;
    }

    public event EventHandler? Changed;

    public WaitingRequestCounts? Counts { get; private set; }

    public int Total => Count(WaitingRequestKind.Club) + Count(WaitingRequestKind.Kraft);

    public int Count(WaitingRequestKind kind) =>
        (kind == WaitingRequestKind.Club ? Counts?.Club : Counts?.Kraft)?.Count ?? 0;

    public Task EnsureLoadedAsync() => _loading ??= LoadAsync();

    public Task RefreshAsync() => _loading = LoadAsync();

    public void Dispose()
    {
        _authStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        _navigationManager.LocationChanged -= OnLocationChanged;
    }

    private async Task LoadAsync()
    {
        int version = Interlocked.Increment(ref _version);
        WaitingRequestCounts? counts = null;

        try
        {
            AuthenticationState state = await _authStateProvider.GetAuthenticationStateAsync();

            if (state.User.Identity?.IsAuthenticated == true)
            {
                await _myAthleteState.EnsureLoadedAsync();

                if (_myAthleteState.AdministeredClub is not null || state.User.IsInRole("Admin"))
                {
                    HttpResponseMessage response = await _httpClient.GetAsync(new Uri("/users/me/waiting-requests", UriKind.Relative));

                    if (response.IsSuccessStatusCode)
                    {
                        counts = await response.Content.ReadFromJsonAsync<WaitingRequestCounts>();
                    }
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException)
        {
            // Without the answer neither the menu nor the front page shows a number.
        }

        // An older answer arriving after a newer one must not overwrite it.
        if (version != Volatile.Read(ref _version) || counts == Counts)
        {
            return;
        }

        Counts = counts;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> task) => _ = RefreshAsync();

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = RefreshAsync();
}
