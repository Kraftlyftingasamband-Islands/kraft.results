using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Auth;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;

namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

/// <summary>
/// The numbers of requests waiting on the signed-in admin, and the signed-in athlete's unseen answers, shared by the
/// menu and the front page. Every signed-in user asks for them; they are read again on every page opened and after
/// every answer, and kept live in between over the waiting-requests stream for whoever can get an answer or give one
/// (docs/adr/0008-live-updates-over-server-sent-events.md).
/// </summary>
public sealed class WaitingRequestsState : IDisposable
{
    private const string StreamPath = "/users/me/waiting-requests/stream";
    private const string AnswersSeenPath = "/users/me/answers-seen";
    private const double ReconnectJitter = 0.2;

    private static readonly TimeSpan FirstReconnectDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestReconnectDelay = TimeSpan.FromSeconds(60);

    private readonly HttpClient _httpClient;
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly MyAthleteState _myAthleteState;
    private readonly NavigationManager _navigationManager;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _streamLock = new();
    private CancellationTokenSource? _stream;
    private Task? _loading;
    private int _version;

    public WaitingRequestsState(
        HttpClient httpClient,
        AuthenticationStateProvider authStateProvider,
        MyAthleteState myAthleteState,
        NavigationManager navigationManager,
        TimeProvider timeProvider)
    {
        _httpClient = httpClient;
        _authStateProvider = authStateProvider;
        _myAthleteState = myAthleteState;
        _navigationManager = navigationManager;
        _timeProvider = timeProvider;
        _authStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
        _navigationManager.LocationChanged += OnLocationChanged;
    }

    public event EventHandler? Changed;

    // What waits on the admin changed since it was last read: a number, or only the set of requests and claims the
    // admin can answer (its revision), such as one arriving as another is answered. Open lists fetch again on it; the
    // first reading, with nothing read before, is not a change.
    public event EventHandler? WaitingSetChanged;

    public WaitingRequestCounts? Counts { get; private set; }

    public IReadOnlyList<UnseenAnswer> Answers => Counts?.Answers ?? [];

    public int Total => Count(WaitingRequestKind.Club) + Count(WaitingRequestKind.Kraft) + Count(WaitingRequestKind.Answers);

    public int Count(WaitingRequestKind kind) => kind switch
    {
        WaitingRequestKind.Club => Counts?.Club?.Count ?? 0,
        WaitingRequestKind.Kraft => Counts?.Kraft?.Count ?? 0,
        _ => Answers.Count,
    };

    public Task EnsureLoadedAsync() => _loading ??= LoadAsync();

    public Task RefreshAsync() => _loading = LoadAsync();

    // The athlete has looked at their answers; the stream clears them on the user's other devices too.
    public async Task MarkAnswersSeenAsync()
    {
        try
        {
            using HttpResponseMessage response = await _httpClient.PostAsync(new Uri(AnswersSeenPath, UriKind.Relative), null, CancellationToken.None);
        }
        catch (HttpRequestException)
        {
            // The answers stay until the next time the athlete looks.
        }

        await RefreshAsync();
    }

    // Opening the athlete page a claim answer is about counts as seeing it.
    public async Task MarkClaimAnswerSeenAsync(string athleteSlug)
    {
        await EnsureLoadedAsync();

        if (Answers.Any(a => a.Kind is UnseenAnswerKind.ClaimApproved or UnseenAnswerKind.ClaimRejected && a.AthleteSlug == athleteSlug))
        {
            await MarkAnswersSeenAsync();
        }
    }

    public void Dispose()
    {
        _authStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        _navigationManager.LocationChanged -= OnLocationChanged;
        StopStream();
    }

    // Spreads reconnects after a deploy so the circuits do not all reconnect at once.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Jitter for a reconnect delay, not a secret.")]
    private static TimeSpan WithJitter(TimeSpan delay) =>
        delay * (1 + (((Random.Shared.NextDouble() * 2) - 1) * ReconnectJitter));

    private static bool HasNewApprovedClaim(WaitingRequestCounts? previous, WaitingRequestCounts? counts) =>
        previous is not null
        && counts is not null
        && counts.Answers.Any(a => a.Kind == UnseenAnswerKind.ClaimApproved && !previous.Answers.Contains(a));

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

                if (_myAthleteState.AdministeredClub is not null
                    || state.User.IsInRole("Admin")
                    || _myAthleteState.Athlete is not null
                    || _myAthleteState.WaitingClaim is not null)
                {
                    EnsureStreaming();
                }

                HttpResponseMessage response = await _httpClient.GetAsync(new Uri("/users/me/waiting-requests", UriKind.Relative), CancellationToken.None);

                if (response.IsSuccessStatusCode)
                {
                    counts = await response.Content.ReadFromJsonAsync<WaitingRequestCounts>(CancellationToken.None);
                }

                // A user whose claim was rejected has neither an athlete nor a waiting claim, but still has an answer.
                if (counts is { Answers.Count: > 0 })
                {
                    EnsureStreaming();
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException)
        {
            // Without the answer neither the menu nor the front page shows a number.
        }

        // An older answer arriving after a newer one must not overwrite it.
        if (version != Volatile.Read(ref _version))
        {
            return;
        }

        Apply(counts);
    }

    private void Apply(WaitingRequestCounts? counts)
    {
        if (counts == Counts)
        {
            return;
        }

        WaitingRequestCounts? previous = Counts;
        Counts = counts;
        Changed?.Invoke(this, EventArgs.Empty);

        // An approved claim gives the user an athlete, and with it "Mín síða".
        if (HasNewApprovedClaim(previous, counts))
        {
            _ = _myAthleteState.RefreshAsync();
        }

        if (previous is not null && counts is not null)
        {
            WaitingSetChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void EnsureStreaming()
    {
        CancellationTokenSource stream;

        lock (_streamLock)
        {
            if (_stream is not null)
            {
                return;
            }

            stream = _stream = new CancellationTokenSource();
        }

        _ = StreamAsync(stream);
    }

    private void StopStream()
    {
        CancellationTokenSource? stream;

        lock (_streamLock)
        {
            stream = _stream;
            _stream = null;
        }

        stream?.Cancel();
        stream?.Dispose();
    }

    // Reconnects after a drop with a doubling delay; stops for good when the stream is refused, until the next
    // refresh opens it again.
    private async Task StreamAsync(CancellationTokenSource stream)
    {
        CancellationToken cancellationToken = stream.Token;
        TimeSpan delay = FirstReconnectDelay;

        try
        {
            while (true)
            {
                StreamEnd end = await ReadStreamAsync(() => delay = FirstReconnectDelay, cancellationToken);

                if (end == StreamEnd.Refused)
                {
                    break;
                }

                await Task.Delay(WithJitter(delay), _timeProvider, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestReconnectDelay.Ticks));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        // Whoever takes the source out of _stream disposes it; StopStream may have taken it already.
        lock (_streamLock)
        {
            if (_stream != stream)
            {
                return;
            }

            _stream = null;
        }

        stream.Dispose();
    }

    private async Task<StreamEnd> ReadStreamAsync(Action onEvent, CancellationToken cancellationToken)
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, new Uri(StreamPath, UriKind.Relative));
            request.Options.Set(AuthorizationMessageHandler.KeepSessionOnUnauthorized, true);

            // Read as it arrives: RequestTimeoutMessageHandler then covers only the wait for the headers.
            using HttpResponseMessage response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return StreamEnd.Refused;
            }

            if (!response.IsSuccessStatusCode)
            {
                return StreamEnd.Dropped;
            }

            await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken);

            await foreach (SseItem<string> item in SseParser.Create(body).EnumerateAsync(cancellationToken))
            {
                ApplyEvent(item.Data);
                onEvent();
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // A deploy, a network drop or a timeout while waiting for the headers: try again.
        }

        return StreamEnd.Dropped;
    }

    private void ApplyEvent(string data)
    {
        WaitingRequestCounts? counts;

        try
        {
            counts = JsonSerializer.Deserialize<WaitingRequestCounts>(data, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return;
        }

        // Newer than any answer still on its way.
        Interlocked.Increment(ref _version);
        Apply(counts);
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> task)
    {
        // The open stream carries the token of whoever was signed in before.
        StopStream();
        _ = RefreshAsync();
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = RefreshAsync();
}
