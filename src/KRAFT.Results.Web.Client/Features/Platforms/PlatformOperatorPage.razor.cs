using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// The operator screen of a running platform (DOMAIN.md § Running a platform). Everything it shows comes from the
// platform's stream; every press names the lifter, lift and round it was meant for, so a stale press is refused.
public sealed partial class PlatformOperatorPage
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, string> _typed = [];
    private ElementReference _root;
    private PlatformFeed? _feed;
    private PlatformState? _state;
    private TimeSpan _serverOffset;
    private bool _connected;
    private bool _busy;
    private string? _error;
    private string? _refusal;
    private int? _focusParticipationId;
    private IJSObjectReference? _keys;
    private DotNetObjectReference<PlatformOperatorPage>? _self;
    private PeriodicTimer? _ticker;

    [Parameter]
    public string Slug { get; set; } = string.Empty;

    [Parameter]
    public int Number { get; set; }

    private bool Offline => !_connected && _refusal is null;

    private bool CanAct => _connected && !_busy && _state?.Current is not null;

    private DateTime ServerNow => TimeProvider.GetUtcNow().UtcDateTime + _serverOffset;

    private TimeSpan AttemptRemaining =>
        _state?.Clock is AttemptClock clock ? clock.StartedAt + Minute - (clock.StoppedAt ?? ServerNow) : Minute;

    public async ValueTask DisposeAsync()
    {
        _ticker?.Dispose();

        if (_feed is not null)
        {
            await _feed.DisposeAsync();
        }

        if (_keys is not null)
        {
            try
            {
                await _keys.InvokeVoidAsync("detach");
                await _keys.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // The circuit is gone, and the page with it.
            }
        }

        _self?.Dispose();
    }

    // Called by the keyboard module: space, G and O.
    [JSInvokable]
    public Task PressAsync(string action) => action switch
    {
        "primary" => PrimaryAsync(),
        "good" => MarkAsync(good: true),
        "bad" => MarkAsync(good: false),
        _ => Task.CompletedTask,
    };

    // Called by the keyboard module on Enter in a weight field, with what the field holds.
    [JSInvokable]
    public Task SaveTypedWeightAsync(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        return SaveWeightAsync(key, value);
    }

    protected override void OnInitialized()
    {
        _feed = new PlatformFeed(HttpClient, Slug, Number, TimeProvider, OnFeedAsync);
        _feed.Start();
        _ticker = new PeriodicTimer(TimeSpan.FromMilliseconds(250), TimeProvider);
        _ = TickAsync(_ticker);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _self = DotNetObjectReference.Create(this);
            _keys = await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./_content/KRAFT.Results.Web.Client/Features/Platforms/PlatformOperatorPage.razor.js");
            await _keys.InvokeVoidAsync("attach", _self, _root);
        }

        if (_focusParticipationId is int participationId && _keys is not null
            && _state?.PendingWeights.Any(p => p.ParticipationId == participationId) == true)
        {
            _focusParticipationId = null;
            await _keys.InvokeVoidAsync("focusWeight", $"{participationId}:");
        }
    }

    private static string WeightKey(int participationId, Discipline discipline, short round) =>
        string.Create(CultureInfo.InvariantCulture, $"{participationId}:{(int)discipline}:{round}");

    private TimeSpan NextWeightRemaining(PendingNextWeight pending) => pending.MarkedAt + Minute - ServerNow;

    private string WeightText(string key, decimal? given)
    {
        if (_typed.TryGetValue(key, out string? typed))
        {
            return typed;
        }

        return given is decimal weight ? DisplayFormat.Weight(weight) : string.Empty;
    }

    private async Task TickAsync(PeriodicTimer ticker)
    {
        try
        {
            while (await ticker.WaitForNextTickAsync())
            {
                if (_state?.Clock is not null || _state?.PendingWeights.Count > 0)
                {
                    await InvokeAsync(StateHasChanged);
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // The page closed.
        }
    }

    private Task OnFeedAsync(PlatformFeedEvent feedEvent) => InvokeAsync(() =>
    {
        if (feedEvent.State is PlatformState state)
        {
            _state = state;
            _serverOffset = state.ServerNow - TimeProvider.GetUtcNow().UtcDateTime;
            _connected = true;
            _refusal = null;
            ForgetSaved(state);
        }
        else if (feedEvent.Status is HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            _connected = false;
            _refusal = feedEvent.Status == HttpStatusCode.Conflict
                ? OperatorText.ForCode(feedEvent.Code)
                : "Þessi pallur fannst ekki eða þú hefur ekki aðgang að honum.";
        }
        else
        {
            _connected = false;
        }

        StateHasChanged();
    });

    // A typed weight is dropped once its field is gone, so a field that opens again starts from the given weight.
    private void ForgetSaved(PlatformState state)
    {
        HashSet<string> open = [.. state.PendingWeights.Select(p => WeightKey(p.ParticipationId, p.Discipline, p.Round))];

        if (state.Position is PlatformPosition position)
        {
            open.UnionWith(state.MissingOpeners.Select(m => WeightKey(m.ParticipationId, position.Discipline, 1)));
        }

        foreach (string key in _typed.Keys.Where(k => !open.Contains(k)).ToList())
        {
            _typed.Remove(key);
        }
    }

    private Task PrimaryAsync()
    {
        if (!CanAct || _state!.Clock?.StoppedAt is not null)
        {
            return Task.CompletedTask;
        }

        return SendAsync(_state.Clock is null ? "bar-ready" : "lift-started", CurrentSlot());
    }

    private async Task MarkAsync(bool good)
    {
        if (!CanAct)
        {
            return;
        }

        LiftCommand slot = CurrentSlot();

        if (await SendAsync("marks", new MarkLiftCommand(slot.ParticipationId, slot.Discipline, slot.Round, good)) && slot.Round < 3)
        {
            _focusParticipationId = slot.ParticipationId;
        }
    }

    private async Task SaveWeightAsync(string key, string? value)
    {
        if (Offline || _busy)
        {
            return;
        }

        string text = value ?? WeightTextFor(key);

        if (!DisplayFormat.TryParseWeight(text, out decimal weight) || weight <= 0)
        {
            _error = OperatorText.ForCode(ErrorCodes.PlatformsWeightMustBePositive);
            StateHasChanged();
            return;
        }

        string[] parts = key.Split(':');
        RequestWeightCommand command = new(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            (Discipline)int.Parse(parts[1], CultureInfo.InvariantCulture),
            short.Parse(parts[2], CultureInfo.InvariantCulture),
            weight);

        if (await SendAsync("requested-weights", command))
        {
            _typed.Remove(key);
        }
    }

    private string WeightTextFor(string key)
    {
        PendingNextWeight? pending = _state?.PendingWeights.FirstOrDefault(p => WeightKey(p.ParticipationId, p.Discipline, p.Round) == key);
        return WeightText(key, pending?.GivenWeight);
    }

    private LiftCommand CurrentSlot() =>
        new(_state!.Current!.ParticipationId, _state.Position!.Discipline, _state.Position.Round);

    // The screen changes only when the stream brings the saved state.
    private async Task<bool> SendAsync<TCommand>(string action, TCommand command)
    {
        _busy = true;
        _error = null;
        StateHasChanged();

        try
        {
            HttpResponseMessage response = await HttpClient.PostAsJsonAsync($"/meets/{Uri.EscapeDataString(Slug)}/platforms/{Number}/{action}", command);

            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            _error = OperatorText.ForCode(await EntryText.ReadErrorCodeAsync(response));
            return false;
        }
        catch (HttpRequestException)
        {
            _error = OperatorText.ForCode(null);
            return false;
        }
        finally
        {
            _busy = false;
            StateHasChanged();
        }
    }
}
