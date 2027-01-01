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

    // How long "Gild" and "Ógild" ignore a click after the attempt changes, so the second click of a double click
    // does not judge the next lifter.
    private static readonly TimeSpan MarkPause = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, string> _typed = [];

    // The rule a weight breaks, by field, as the server named it; the next save of the same value confirms it.
    private readonly Dictionary<string, string> _warnings = [];
    private readonly Dictionary<string, string> _corrections = [];
    private readonly Dictionary<string, bool> _correctedGood = [];
    private RackForm _rack = new();

    // The lift whose rack settings the correction dialog edits; null when the meet has no lift with a rack.
    private Discipline? _rackLift;

    // The lifter's settings when the dialog, or its choice of lift, was opened. The row follows the stream meanwhile, so
    // a comparison with it would send back a setting changed elsewhere.
    private RackSettings _openedRack = RackSettings.None;
    private PlatformTableRow? _editing;

    // The key of the weight open as a field in the lifting group's table or a waiting group's; one at a time.
    private string? _tableEdit;
    private string? _focusCellKey;
    private string? _focusFieldKey;
    private string? _dialogError;
    private ElementReference _root;
    private ElementReference _printButton;
    private PlatformFeed? _feed;
    private PlatformState? _state;
    private TimeSpan _serverOffset;
    private DateTimeOffset? _attemptChangedAt;
    private bool _connected;
    private bool _busy;
    private string? _error;
    private string? _refusal;

    // A lift just marked or skipped, whose next round's weight field takes the focus once a state shows it.
    private LiftCommand? _awaitedField;

    // The action last undone here. The button and Ctrl+Z are off while the state still names it, as the answer can come
    // before the stream's new state.
    private int? _undoneId;

    private IJSObjectReference? _keys;
    private DotNetObjectReference<PlatformOperatorPage>? _self;
    private PeriodicTimer? _ticker;

    // The platform the feed follows. The router reuses the page when only the number changes, so a switch restarts
    // the feed, and an event or an answer that arrives for an earlier platform is ignored by its generation.
    private (string Slug, int Number)? _platform;
    private int _generation;

    [Parameter]
    public string Slug { get; set; } = string.Empty;

    [Parameter]
    public int Number { get; set; }

    private bool Offline => !_connected && _refusal is null;

    private bool CanAct => _connected && !_busy && _state?.Current is not null;

    private PlatformUndoAction? ActionToUndo => _state?.Undo is PlatformUndoAction undo && undo.PlatformActionId != _undoneId ? undo : null;

    private string? MarkKeyClass => _state?.Clock is null ? "op-key--off" : null;

    private DateTime ServerNow => TimeProvider.GetUtcNow().UtcDateTime + _serverOffset;

    private TimeSpan AttemptRemaining =>
        _state?.Clock is AttemptClock clock ? clock.StartedAt + Minute - (clock.StoppedAt ?? ServerNow) : Minute;

    public async ValueTask DisposeAsync()
    {
        // A switch still waiting for the previous feed to stop then starts no new one.
        _generation++;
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
            catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException)
            {
                // The connection is lost, and the script goes with the page.
            }
        }

        _self?.Dispose();
    }

    // Called by the keyboard module: space, G, O and Ctrl+Z. A key press does not show whom it judges, so G and O need
    // the bar made ready for the current lifter.
    [JSInvokable]
    public Task PressAsync(string action) => action switch
    {
        "primary" => PrimaryAsync(),
        "good" when _state?.Clock is not null => MarkAsync(good: true),
        "bad" when _state?.Clock is not null => MarkAsync(good: false),
        "undo" => UndoAsync(),
        _ => Task.CompletedTask,
    };

    // Called by the keyboard module on Enter in a weight field, with what the field holds.
    [JSInvokable]
    public Task SaveTypedWeightAsync(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        return SaveWeightAsync(key, value);
    }

    // Called by the keyboard module on Enter in a weight field of the correction dialog: what its "Vista" or "Skrá" does.
    [JSInvokable]
    public async Task SaveDialogWeightAsync(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (_editing is not PlatformTableRow row || Offline || _busy)
        {
            return;
        }

        _corrections[key] = value;

        if (row.Marked.FirstOrDefault(m => WeightKey(row.ParticipationId, m.Discipline, m.Round) == key) is PlatformMarkedAttempt marked)
        {
            await CorrectAttemptAsync(row, marked);
        }
        else if (row.Openers.FirstOrDefault(o => WeightKey(row.ParticipationId, o.Discipline, 1) == key) is PlatformOpener opener)
        {
            await SaveOpenerAsync(row, opener);
        }
    }

    // Called by the keyboard module on Escape in the table field.
    [JSInvokable]
    public Task CancelTableWeightAsync(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return InvokeAsync(() => CloseTableWeight(key));
    }

    protected override void OnInitialized()
    {
        _ticker = new PeriodicTimer(TimeSpan.FromMilliseconds(250), TimeProvider);
        _ = TickAsync(_ticker);
    }

    protected override async Task OnParametersSetAsync()
    {
        if (_platform == (Slug, Number))
        {
            return;
        }

        bool switched = _platform is not null;
        bool dialogOpen = _editing is not null;
        _platform = (Slug, Number);
        int generation = ++_generation;
        PlatformFeed? previous = _feed;
        _feed = null;
        Forget();

        if (previous is not null)
        {
            await previous.DisposeAsync();
        }

        if (generation != _generation)
        {
            return;
        }

        _feed = new PlatformFeed(HttpClient, Slug, Number, TimeProvider, feedEvent => OnFeedAsync(generation, feedEvent));
        _feed.Start();

        if (dialogOpen)
        {
            await JSRuntime.InvokeVoidAsync("Kraftresults.closeDialog", "op-correct");
        }

        // The bar's link keeps focus after it opened this platform, by mouse or by Enter; the keys act once it leaves.
        if (switched && _keys is not null)
        {
            await _keys.InvokeVoidAsync("leaveBar");
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _self = DotNetObjectReference.Create(this);
            _keys = await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./Features/Platforms/PlatformOperatorPage.razor.js");
            await _keys.InvokeVoidAsync("attach", _self, _root);
        }

        if (_keys is not null && _focusFieldKey is string fieldKey)
        {
            _focusFieldKey = null;
            await _keys.InvokeVoidAsync("focusField", fieldKey);
        }

        if (_keys is not null && _focusCellKey is string cellKey)
        {
            _focusCellKey = null;
            await _keys.InvokeVoidAsync("focusCell", cellKey);
        }

        if (_keys is not null && _awaitedField is LiftCommand finished && _state is PlatformState state)
        {
            string key = WeightKey(finished.ParticipationId, finished.Discipline, (short)(finished.Round + 1));

            if (NextWeightKeys(state).Contains(key))
            {
                _awaitedField = null;
                await _keys.InvokeVoidAsync("focusWeight", key);
            }
            else if (!IsStillOpen(state, finished))
            {
                _awaitedField = null;
            }
        }
    }

    private static string WeightKey(int participationId, Discipline discipline, short round) =>
        string.Create(CultureInfo.InvariantCulture, $"{participationId}:{(int)discipline}:{round}");

    private static bool IsChangeable(PlatformTableRow row, PlatformAttemptCell cell) =>
        !row.Withdrawn && !cell.Skipped && cell.Weight is not null && cell.Good is null;

    // The fields on the pending and the missing cards.
    private static HashSet<string> NextWeightKeys(PlatformState state)
    {
        HashSet<string> keys = [.. state.PendingWeights.Select(p => WeightKey(p.ParticipationId, p.Discipline, p.Round))];

        if (state.Position is PlatformPosition position)
        {
            keys.UnionWith(state.MissingOpeners.Select(m => WeightKey(m.ParticipationId, position.Discipline, m.Round)));
        }

        return keys;
    }

    // Whether the lift is neither marked nor skipped in the state, so its field may still come.
    private static bool IsStillOpen(PlatformState state, LiftCommand lift) =>
        state.Position?.Discipline == lift.Discipline
        && state.Table.FirstOrDefault(r => r.ParticipationId == lift.ParticipationId) is PlatformTableRow row
        && row.Attempts[lift.Round - 1] is { Skipped: false, Good: null };

    // The lifter, lift and round up now; null while nobody is.
    private static LiftCommand? AttemptOf(PlatformState state) =>
        state is { Current: PlatformLifter lifter, Position: PlatformPosition position }
            ? new(lifter.ParticipationId, position.Discipline, position.Round)
            : null;

    private static string SavedText(decimal? saved) => saved is decimal weight ? DisplayFormat.AttemptWeight(weight) : string.Empty;

    private static int EditedParticipation(string key) => int.Parse(key.Split(':')[0], CultureInfo.InvariantCulture);

    private static int EditedDiscipline(string key) => int.Parse(key.Split(':')[1], CultureInfo.InvariantCulture);

    private static int EditedRound(string key) => int.Parse(key.Split(':')[2], CultureInfo.InvariantCulture);

    private static async Task<ErrorResponse?> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ErrorResponse>();
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private string SaveLabel(string key, string label = "Skrá") => _warnings.ContainsKey(key) ? $"{label} samt" : label;

    private void Type(string key, object? value)
    {
        _typed[key] = value?.ToString() ?? string.Empty;
        _warnings.Remove(key);
    }

    private string CorrectionText(string key, decimal weight) =>
        _corrections.TryGetValue(key, out string? typed) ? typed : DisplayFormat.AttemptWeight(weight);

    private string OpenerText(string key, decimal? saved) =>
        _corrections.TryGetValue(key, out string? typed) ? typed : SavedText(saved);

    private bool CorrectionGood(string key, bool good) => _correctedGood.TryGetValue(key, out bool chosen) ? chosen : good;

    private void TypeCorrection(string key, object? value)
    {
        _corrections[key] = value?.ToString() ?? string.Empty;
        _warnings.Remove(key);
    }

    private void ChooseGood(string key, object? value)
    {
        _correctedGood[key] = string.Equals(value?.ToString(), "true", StringComparison.OrdinalIgnoreCase);
        _warnings.Remove(key);
    }

    private TimeSpan NextWeightRemaining(PendingNextWeight pending) => pending.MarkedAt + Minute - ServerNow;

    private void OpenTableWeight(string key)
    {
        if (_tableEdit is string previous)
        {
            DropTableEdit(previous);
        }

        _tableEdit = key;
        _focusFieldKey = key;
    }

    private void CloseTableWeight(string key)
    {
        if (_tableEdit != key)
        {
            return;
        }

        DropTableEdit(key);
        _focusCellKey = key;
        StateHasChanged();
    }

    private void DropTableEdit(string key)
    {
        _tableEdit = null;
        _typed.Remove(key);
        _warnings.Remove(key);
    }

    // Whether the table's weight of a key can still be changed, and the weight saved there (null for a missing opener).
    // The lifting group's cells are changeable while not judged or skipped; a waiting group's opener, while the lift is
    // among the lifter's Openers.
    private bool TryChangeable(string key, out decimal? saved)
    {
        saved = null;
        string[] parts = key.Split(':');
        int id = int.Parse(parts[0], CultureInfo.InvariantCulture);
        int discipline = int.Parse(parts[1], CultureInfo.InvariantCulture);
        int round = int.Parse(parts[2], CultureInfo.InvariantCulture);

        if (_state is null)
        {
            return false;
        }

        if (_state.Position is PlatformPosition position
            && (int)position.Discipline == discipline
            && _state.Table.FirstOrDefault(r => r.ParticipationId == id) is PlatformTableRow row)
        {
            if (round < 1 || round > row.Attempts.Count)
            {
                return false;
            }

            PlatformAttemptCell cell = row.Attempts[round - 1];
            saved = cell.Weight;
            return IsChangeable(row, cell);
        }

        PlatformTableRow? waiting = round == 1
            ? _state.OtherGroups.Where(g => (int)g.Discipline == discipline).SelectMany(g => g.Rows).FirstOrDefault(r => r.ParticipationId == id)
            : null;

        if (waiting is null || waiting.Withdrawn || waiting.Openers.FirstOrDefault(o => (int)o.Discipline == discipline) is not PlatformOpener opener)
        {
            return false;
        }

        saved = opener.Weight;
        return true;
    }

    private string WeightText(string key, decimal? saved) =>
        _typed.TryGetValue(key, out string? typed) ? typed : SavedText(saved);

    private async Task TickAsync(PeriodicTimer ticker)
    {
        try
        {
            while (await ticker.WaitForNextTickAsync())
            {
                if (_state?.Clock is not null || _state?.Wait is not null || _state?.PendingWeights.Count > 0)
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

    // Drops everything shown or typed for the platform left, so nothing of it reaches the next one. The buttons stay
    // off until the new platform's first state arrives.
    private void Forget()
    {
        _state = null;
        _attemptChangedAt = null;
        _typed.Clear();
        _warnings.Clear();
        _corrections.Clear();
        _correctedGood.Clear();
        _editing = null;
        _tableEdit = null;
        _focusCellKey = null;
        _focusFieldKey = null;
        _rackLift = null;
        _rack = new RackForm();
        _dialogError = null;
        _error = null;
        _refusal = null;
        _connected = false;
        _busy = false;
        _awaitedField = null;
        _undoneId = null;
    }

    private Task OnFeedAsync(int generation, PlatformFeedEvent feedEvent) => InvokeAsync(() =>
    {
        if (generation != _generation)
        {
            return;
        }

        if (feedEvent.State is PlatformState state)
        {
            if (_state is not null && AttemptOf(_state) != AttemptOf(state))
            {
                _attemptChangedAt = TimeProvider.GetUtcNow();
            }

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

    // A typed weight and its warning are dropped once their field is gone, so a field that opens again starts from the
    // given weight.
    private void ForgetSaved(PlatformState state)
    {
        if (_tableEdit is string edited && !TryChangeable(edited, out _))
        {
            // A waiting group that starts lifting turns its missing opener into the "vantar opnun" card of the same key,
            // which keeps what was typed.
            bool becameCard = state.Position is PlatformPosition lifting
                && state.MissingOpeners.Any(m => WeightKey(m.ParticipationId, lifting.Discipline, m.Round) == edited);

            if (becameCard)
            {
                _tableEdit = null;
            }
            else
            {
                DropTableEdit(edited);
            }
        }

        HashSet<string> open = NextWeightKeys(state);

        if (_tableEdit is not null)
        {
            open.Add(_tableEdit);
        }

        foreach (string key in _typed.Keys.Where(k => !open.Contains(k)).ToList())
        {
            _typed.Remove(key);
        }

        if (_editing is not null)
        {
            _editing = state.Table.Concat(state.OtherGroups.SelectMany(g => g.Rows))
                .FirstOrDefault(r => r.ParticipationId == _editing.ParticipationId);
        }
        else
        {
            foreach (string key in _warnings.Keys.Where(k => !open.Contains(k)).ToList())
            {
                _warnings.Remove(key);
            }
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
        // A clock means the bar was made ready for this attempt, so the press is meant for it.
        if (!CanAct || (_state!.Clock is null && TimeProvider.GetUtcNow() - _attemptChangedAt < MarkPause))
        {
            return;
        }

        LiftCommand slot = CurrentSlot();

        if (await SendAsync("marks", new MarkLiftCommand(slot.ParticipationId, slot.Discipline, slot.Round, good)) && slot.Round < 3)
        {
            _awaitedField = slot;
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

        if (key == _tableEdit && TryChangeable(key, out decimal? saved) && saved == weight)
        {
            CloseTableWeight(key);
            return;
        }

        string[] parts = key.Split(':');
        RequestWeightCommand command = new(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            (Discipline)int.Parse(parts[1], CultureInfo.InvariantCulture),
            short.Parse(parts[2], CultureInfo.InvariantCulture),
            weight,
            _warnings.ContainsKey(key));

        if (await SendAsync("requested-weights", command, key))
        {
            _typed.Remove(key);

            if (key == _tableEdit)
            {
                CloseTableWeight(key);
            }
        }
    }

    private async Task UndoAsync()
    {
        if (Offline || _busy || ActionToUndo is not PlatformUndoAction action)
        {
            return;
        }

        if (await SendAsync("undo", new UndoCommand(action.PlatformActionId)))
        {
            _undoneId = action.PlatformActionId;
            StateHasChanged();
        }
    }

    // Squat and bench have rack settings; the deadlift has none.
    private List<Discipline> RackLifts() => [.. (_state?.Lifts ?? []).Where(d => d != Discipline.Deadlift)];

    private async Task OpenCorrectionAsync(PlatformTableRow row)
    {
        if (_tableEdit is string open)
        {
            DropTableEdit(open);
        }

        _editing = row;
        _dialogError = null;
        _corrections.Clear();
        _correctedGood.Clear();
        List<Discipline> rackLifts = RackLifts();
        _rackLift = _state?.Position?.Discipline is Discipline current && rackLifts.Contains(current)
            ? current
            : rackLifts.Cast<Discipline?>().FirstOrDefault();
        _openedRack = row.Settings;
        _rack = _rackLift is Discipline lift ? RackForm.ForLift(row.Settings, lift) : new RackForm();
        StateHasChanged();
        await JSRuntime.InvokeVoidAsync("Kraftresults.showDialog", "op-correct");
    }

    private async Task CloseCorrectionAsync()
    {
        _editing = null;
        _dialogError = null;

        if (_state is PlatformState state)
        {
            ForgetSaved(state);
        }

        await JSRuntime.InvokeVoidAsync("Kraftresults.closeDialog", "op-correct");
    }

    private async Task CorrectAttemptAsync(PlatformTableRow row, PlatformMarkedAttempt marked)
    {
        string key = WeightKey(row.ParticipationId, marked.Discipline, marked.Round);

        if (!DisplayFormat.TryParseWeight(CorrectionText(key, marked.Weight), out decimal weight) || weight <= 0)
        {
            _dialogError = OperatorText.ForCode(ErrorCodes.PlatformsWeightMustBePositive);
            StateHasChanged();
            return;
        }

        CorrectAttemptCommand command = new(row.ParticipationId, marked.Discipline, marked.Round, weight, CorrectionGood(key, marked.Good), _warnings.ContainsKey(key));

        if (await SendAsync("corrections/attempts", command, key))
        {
            _corrections.Remove(key);
            _correctedGood.Remove(key);
        }
    }

    private async Task SaveOpenerAsync(PlatformTableRow row, PlatformOpener opener)
    {
        string key = WeightKey(row.ParticipationId, opener.Discipline, 1);
        string text = OpenerText(key, opener.Weight);
        _dialogError = null;
        StateHasChanged();

        if (opener.Weight is null && string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (!DisplayFormat.TryParseWeight(text, out decimal weight) || weight <= 0)
        {
            _dialogError = OperatorText.ForCode(ErrorCodes.PlatformsWeightMustBePositive);
            StateHasChanged();
            return;
        }

        if (weight == opener.Weight)
        {
            return;
        }

        RequestWeightCommand command = new(row.ParticipationId, opener.Discipline, 1, weight, _warnings.ContainsKey(key));

        if (await SendAsync("requested-weights", command, key))
        {
            _corrections.Remove(key);
        }
    }

    private Task ExtraAttemptAsync(PlatformTableRow row, PlatformMarkedAttempt marked) =>
        SendFromDialogAsync("extra-attempts", new LiftCommand(row.ParticipationId, marked.Discipline, marked.Round));

    // The focus is asked for after the dialog has closed, as closing puts it back on the button that opened the dialog.
    private async Task SkipAsync(PlatformTableRow row)
    {
        LiftCommand skip = new(row.ParticipationId, _state!.Position!.Discipline, _state.Position.Round);
        int generation = _generation;

        if (!await SendAsync("skips", skip))
        {
            return;
        }

        await CloseCorrectionAsync();

        if (generation == _generation && skip.Round < 3)
        {
            _awaitedField = skip;
            StateHasChanged();
        }
    }

    private Task WithdrawAsync(PlatformTableRow row, bool withdraw) =>
        SendFromDialogAsync(withdraw ? "withdrawals" : "resumptions", new ParticipantCommand(row.ParticipationId));

    private void ChooseRackLift(PlatformTableRow row, object? value)
    {
        if (Enum.TryParse(value?.ToString(), out Discipline lift))
        {
            _rackLift = lift;
            _openedRack = row.Settings;
            _rack = RackForm.ForLift(row.Settings, lift);
        }
    }

    private async Task CorrectRackAsync(PlatformTableRow row)
    {
        if (_rackLift is not Discipline lift || !_rack.TryRead(_openedRack, lift, out RackSettings? settings))
        {
            _dialogError = OperatorText.ForCode(ErrorCodes.WeighInRackSettingOutOfRange);
            return;
        }

        IReadOnlyList<RackSetting> changed = RackForm.Changed(_openedRack, settings);
        _dialogError = null;

        if (changed.Count == 0)
        {
            return;
        }

        RackSettings opened = _openedRack;

        // Unless the dialog has since been opened anew, what was saved is what the next save is compared with.
        if (await SendAsync("corrections/rack", new CorrectRackCommand(row.ParticipationId, settings, changed)) && ReferenceEquals(opened, _openedRack))
        {
            _openedRack = settings;
        }
    }

    private async Task SendFromDialogAsync<TCommand>(string action, TCommand command)
    {
        if (await SendAsync(action, command))
        {
            await CloseCorrectionAsync();
        }
    }

    private string WeightTextFor(string key)
    {
        PendingNextWeight? pending = _state?.PendingWeights.FirstOrDefault(p => WeightKey(p.ParticipationId, p.Discipline, p.Round) == key);
        return WeightText(key, pending?.GivenWeight ?? (key == _tableEdit && TryChangeable(key, out decimal? saved) ? saved : null));
    }

    private LiftCommand CurrentSlot() => AttemptOf(_state!)!;

    // The screen changes only when the stream brings the saved state.
    // A warning goes under the field it is for; other errors under the dialog when it is open, else under the header.
    private async Task<bool> SendAsync<TCommand>(string action, TCommand command, string? field = null)
    {
        int generation = _generation;
        _busy = true;
        _error = null;
        _dialogError = null;
        StateHasChanged();

        try
        {
            HttpResponseMessage response = await HttpClient.PostAsJsonAsync($"/meets/{Uri.EscapeDataString(Slug)}/platforms/{Number}/{action}", command);

            if (generation != _generation)
            {
                return false;
            }

            if (response.IsSuccessStatusCode)
            {
                if (field is not null)
                {
                    _warnings.Remove(field);
                }

                return true;
            }

            ErrorResponse? error = await ReadErrorAsync(response);

            if (generation != _generation)
            {
                return false;
            }

            if (error?.Code == ErrorCodes.PlatformsWeightBreaksRule && field is not null)
            {
                _warnings[field] = error.Description;
            }
            else if (_editing is not null)
            {
                _dialogError = OperatorText.ForCode(error?.Code);
            }
            else
            {
                _error = OperatorText.ForCode(error?.Code);
            }

            return false;
        }
        catch (HttpRequestException)
        {
            if (generation == _generation)
            {
                _error = OperatorText.ForCode(null);
            }

            return false;
        }
        finally
        {
            if (generation == _generation)
            {
                _busy = false;
                StateHasChanged();
            }
        }
    }
}
