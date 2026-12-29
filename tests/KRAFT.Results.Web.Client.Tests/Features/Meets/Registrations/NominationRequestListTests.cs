using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class NominationRequestListTests : IDisposable
{
    private const string MeetSlug = "islandsmot-2027";

    private readonly BunitContext _context = new();
    private readonly ApprovalHandler _handler = new();
    private TaskCompletionSource? _reloadGate;
    private int _reloads;

    public NominationRequestListTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
#pragma warning disable CA2000 // HttpClient lifetime is managed by the DI container.
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
#pragma warning restore CA2000
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        _context.AddAuthorization().SetAuthorized("anna");
    }

    [Fact]
    public void KeepsOtherRowsUsable_WhileAnApprovalWaitsForItsAnswer()
    {
        // Arrange
        _handler.Hold(12);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"));

        // Act
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();

        // Assert
        Eventually.Assert(() => _handler.Sent.ShouldBe([12]));
        Controls(Row(cut, 12)).ShouldAllBe(c => c.HasAttribute("disabled"));
        Controls(Row(cut, 13)).ShouldAllBe(c => !c.HasAttribute("disabled"));
    }

    [Fact]
    public void KeepsTheRowLocked_UntilItsAnswerHasComeAndTheListHasReloaded()
    {
        // Arrange
        _handler.Hold(12);
        _reloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"));
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();
        Eventually.Assert(() => _handler.Sent.ShouldBe([12]));

        // Act
        _handler.Release(12);

        // Assert
        Eventually.Assert(() => _reloads.ShouldBe(1));
        Controls(Row(cut, 12)).ShouldAllBe(c => c.HasAttribute("disabled"));
        _reloadGate.SetResult();
        cut.WaitForAssertion(() => Controls(Row(cut, 12)).ShouldAllBe(c => !c.HasAttribute("disabled")));
    }

    [Fact]
    public void SendsApprovalsOneAfterAnother_InTheOrderPressed_WithTheClassesChosenWhenPressed()
    {
        // Arrange
        _handler.Hold(12);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"));
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();
        Eventually.Assert(() => _handler.Sent.ShouldBe([12]));
        Row(cut, 13).QuerySelector("select[aria-label=Þyngdarflokkur]")!.Change("3");

        // Act
        Row(cut, 13).QuerySelector(".nomination-request-approve")!.Click();

        // Assert
        Controls(Row(cut, 13)).ShouldAllBe(c => c.HasAttribute("disabled"));
        _handler.Sent.ShouldBe([12]);
        _handler.Release(12);
        Eventually.Assert(() => _handler.Sent.ShouldBe([12, 13]));
        _handler.MostAtOnce.ShouldBe(1);
        _handler.Bodies[13].ShouldBe("{\"ageCategorySlug\":\"open\",\"weightCategoryId\":3,\"requestedAgeCategorySlug\":\"open\",\"requestedWeightCategoryId\":4}");
    }

    [Fact]
    public void SendsTheNextApproval_AfterTheFirstIsRefused_AndFreesTheRefusedRow()
    {
        // Arrange
        _handler.Hold(12);
        _handler.Refuse(12, ErrorCodes.NominationsAthleteBanned);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"));
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();
        Row(cut, 13).QuerySelector(".nomination-request-approve")!.Click();

        // Act
        _handler.Release(12);

        // Assert
        Eventually.Assert(() => _handler.Sent.ShouldBe([12, 13]));
        cut.WaitForAssertion(() => Controls(Row(cut, 12)).ShouldAllBe(c => !c.HasAttribute("disabled")));
    }

    [Fact]
    public void SendsTheNextApproval_AfterTheFirstFails()
    {
        // Arrange
        _handler.Hold(12);
        _handler.Fail(12);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"));
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();
        Row(cut, 13).QuerySelector(".nomination-request-approve")!.Click();

        // Act
        _handler.Release(12);

        // Assert
        Eventually.Assert(() => _handler.Sent.ShouldBe([12, 13]));
        cut.WaitForAssertion(() => Messages(cut).ShouldBe(["Jón Jónsson: Villa kom upp. Reyndu aftur síðar."]));
        cut.WaitForAssertion(() => Controls(Row(cut, 12)).ShouldAllBe(c => !c.HasAttribute("disabled")));
    }

    [Fact]
    public void SendsNothingMore_WhenTheSameRowIsPressedAgain()
    {
        // Arrange
        _handler.Hold(12);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"));
        IElement approve = Row(cut, 12).QuerySelector(".nomination-request-approve")!;
        approve.Click();
        Eventually.Assert(() => _handler.Sent.ShouldBe([12]));

        // Act
        approve.Click();
        _handler.Release(12);

        // Assert
        cut.WaitForAssertion(() => Controls(Row(cut, 12)).ShouldAllBe(c => !c.HasAttribute("disabled")));
        _handler.Sent.ShouldBe([12]);
    }

    [Fact]
    public void NamesTheLifter_InEachRefusal_OnItsOwnLine()
    {
        // Arrange
        _handler.Hold(12);
        _handler.Refuse(12, ErrorCodes.NominationsAthleteBanned);
        _handler.Refuse(13, ErrorCodes.NominationsRequestNotWaiting);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"));
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();
        Row(cut, 13).QuerySelector(".nomination-request-approve")!.Click();

        // Act
        _handler.Release(12);

        // Assert
        cut.WaitForAssertion(() => Messages(cut).ShouldBe(
        [
            "Jón Jónsson: Keppandinn uppfyllir ekki skilyrði til að keppa á mótinu.",
            "Anna Sigurðardóttir: Beiðninni hefur þegar verið svarað. Listinn hefur verið uppfærður.",
        ]));
        cut.FindAll(".claims-message").ShouldAllBe(m => m.GetAttribute("role") == "alert");
    }

    [Fact]
    public void ClearsTheMessages_WhenApprovingWhileNoApprovalIsOnItsWay()
    {
        // Arrange
        _handler.Refuse(12, ErrorCodes.NominationsAthleteBanned);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"));
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();
        cut.WaitForAssertion(() => Messages(cut).Count.ShouldBe(1));
        cut.WaitForAssertion(() => Controls(Row(cut, 12)).ShouldAllBe(c => !c.HasAttribute("disabled")));
        _handler.Hold(13);

        // Act
        Row(cut, 13).QuerySelector(".nomination-request-approve")!.Click();

        // Assert
        Eventually.Assert(() => _handler.Sent.ShouldBe([12, 13]));
        Messages(cut).ShouldBeEmpty();
    }

    [Fact]
    public void KeepsTheMessages_WhenApprovingWhileAnotherApprovalIsOnItsWay()
    {
        // Arrange
        _handler.Hold(12);
        _handler.Hold(13);
        _handler.Refuse(12, ErrorCodes.NominationsAthleteBanned);
        IRenderedComponent<NominationRequestList> cut = Render(Item(12, "Jón Jónsson"), Item(13, "Anna Sigurðardóttir"), Item(14, "Gunnar Gunnarsson"));
        Row(cut, 12).QuerySelector(".nomination-request-approve")!.Click();
        Row(cut, 13).QuerySelector(".nomination-request-approve")!.Click();
        _handler.Release(12);
        cut.WaitForAssertion(() => Messages(cut).Count.ShouldBe(1));
        Eventually.Assert(() => _handler.Sent.ShouldBe([12, 13]));

        // Act
        Row(cut, 14).QuerySelector(".nomination-request-approve")!.Click();

        // Assert
        Messages(cut).ShouldBe(["Jón Jónsson: Keppandinn uppfyllir ekki skilyrði til að keppa á mótinu."]);
        _handler.Release(13);
        Eventually.Assert(() => _handler.Sent.ShouldBe([12, 13, 14]));
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler.Dispose();
    }

    private static IElement Row(IRenderedComponent<NominationRequestList> cut, int nominationId) =>
        cut.FindAll(".nomination-request")[nominationId - 12];

    // Both selects and both buttons; an age category with one option is disabled anyway, so each row offers two.
    private static IEnumerable<IElement> Controls(IElement row) =>
        row.QuerySelectorAll("select, button");

    private static List<string> Messages(IRenderedComponent<NominationRequestList> cut) =>
        [.. cut.FindAll(".claims-message").Select(m => m.TextContent)];

    private static LiveRow<NominationRequestItem> Item(int id, string name) =>
        new(
            new NominationRequestItem(
                id,
                MeetSlug,
                name,
                "2006 · Óskaði 08.01.2027",
                "open",
                4,
                [
                    new NominationAgeCategoryOption("open", "Opinn flokkur", [new(3, "63"), new(4, "69")]),
                    new NominationAgeCategoryOption("junior", "Unglingaflokkur", [new(3, "63"), new(4, "69")]),
                ]),
            LiveRowState.Waiting);

    private IRenderedComponent<NominationRequestList> Render(params LiveRow<NominationRequestItem>[] rows) =>
        _context.Render<NominationRequestList>(p => p
            .Add(l => l.Requests, rows)
            .Add(l => l.OnChanged, EventCallback.Factory.Create(this, ReloadAsync)));

    private Task ReloadAsync()
    {
        _reloads++;
        return _reloadGate?.Task ?? Task.CompletedTask;
    }

    // Answers each approval at once, or once released; counts how many are answered at the same time.
    private sealed class ApprovalHandler : HttpMessageHandler
    {
        private readonly Lock _lock = new();
        private readonly List<int> _sent = [];
        private readonly Dictionary<int, string> _bodies = [];
        private readonly Dictionary<int, TaskCompletionSource> _holds = [];
        private readonly Dictionary<int, string> _refusals = [];
        private readonly HashSet<int> _failures = [];
        private int _atOnce;

        internal int MostAtOnce { get; private set; }

        internal IReadOnlyList<int> Sent
        {
            get
            {
                lock (_lock)
                {
                    return [.. _sent];
                }
            }
        }

        internal Dictionary<int, string> Bodies
        {
            get
            {
                lock (_lock)
                {
                    return new Dictionary<int, string>(_bodies);
                }
            }
        }

        internal void Hold(int nominationId)
        {
            lock (_lock)
            {
                _holds[nominationId] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        internal void Release(int nominationId)
        {
            lock (_lock)
            {
                _holds[nominationId].SetResult();
            }
        }

        internal void Refuse(int nominationId, string code)
        {
            lock (_lock)
            {
                _refusals[nominationId] = code;
            }
        }

        internal void Fail(int nominationId)
        {
            lock (_lock)
            {
                _failures.Add(nominationId);
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Get)
            {
                return path == "/users/me"
                    ? Ok(new CurrentUser(null, null, null))
                    : Ok(new WaitingRequestCounts(new WaitingRequestCount(0, null), null, "r1", []));
            }

            int nominationId = int.Parse(path.Split('/')[4], System.Globalization.CultureInfo.InvariantCulture);
            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Task hold;
            string? refusal;
            bool fails;

            lock (_lock)
            {
                _sent.Add(nominationId);
                _bodies[nominationId] = body;
                _atOnce++;
                MostAtOnce = Math.Max(MostAtOnce, _atOnce);
                hold = _holds.TryGetValue(nominationId, out TaskCompletionSource? gate) ? gate.Task : Task.CompletedTask;
                refusal = _refusals.GetValueOrDefault(nominationId);
                fails = _failures.Contains(nominationId);
            }

            await hold;

            lock (_lock)
            {
                _atOnce--;
            }

            if (fails)
            {
                throw new HttpRequestException("The server could not be reached.");
            }

            return refusal is null
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(refusal, "error")) };
        }

        private static HttpResponseMessage Ok<T>(T value) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
