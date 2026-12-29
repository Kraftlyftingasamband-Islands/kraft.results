using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;
using KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

// The operator screen's correction dialog for lifters of groups other than the one lifting.
public sealed class PlatformOperatorPageTests : IDisposable
{
    private const string Slug = "running-meet";

    // The feed runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly BunitContext _context = new();
    private readonly PlatformApi _api = new();
    private readonly HttpClient _httpClient;

    public PlatformOperatorPageTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _httpClient = new HttpClient(_api, disposeHandler: false) { BaseAddress = new Uri("https://api.example.com") };
        _context.Services.AddSingleton(_httpClient);
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
    }

    [Fact]
    public void ListsAFinishedGroup_AndOpensItsLifterInTheCorrectionDialog()
    {
        // Arrange
        _api.Current = State(position: new PlatformPosition(2, DayPart.First, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others h3").TextContent.ShouldBe("Holl 1, hnébeygja"), Patience);

        // Act
        cut.Find(".op-others .op-link").Click();

        // Assert
        cut.Find(".op-dialog-context").TextContent.ShouldBe("Alda Sif, nr. 4");
        cut.FindAll(".op-dialog-attempt input").Select(i => i.GetAttribute("value")).ShouldBe(["100,0", "105,0", "107,5"]);
        cut.FindAll(".op-dialog-actions button").Select(b => b.TextContent).ShouldNotContain("Sleppa tilraun");
    }

    [Fact]
    public void OffersTheFourPositionsInOrder_StartingOnBein_InTheRackDialog()
    {
        // Arrange
        _api.Current = State(position: new PlatformPosition(2, DayPart.First, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others .op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);

        // Act
        cut.Find(".op-others .op-link").Click();

        // Assert
        cut.FindAll(".op-dialog-heading").Select(h => h.TextContent).ShouldContain("Hnébeygjustatíf");
        AngleSharp.Dom.IElement select = cut.Find(".op-dialog-rack > label:not(.op-dialog-rack-lift) select");
        select.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Bein", "Inn", "Vinstri inn", "Hægri inn"]);
        select.QuerySelectorAll("option").Single(o => o.HasAttribute("selected")).TextContent.ShouldBe("Bein");
    }

    [Theory]
    [InlineData(14, null, "Bein", "Statíf 14, bein")]
    [InlineData(null, SquatRackPosition.Straight, "–", "")]
    [InlineData(11, SquatRackPosition.LeftIn, "Vinstri inn", "Statíf 11, vinstri inn")]
    public void ShowsTheShownPosition_InTheLineAndThePositionColumn(int? height, SquatRackPosition? position, string column, string line)
    {
        // Arrange
        RackSettings settings = RackSettings.None with { SquatRackHeight = height, SquatRackPosition = position };
        _api.Current = State(new PlatformPosition(1, DayPart.First, Discipline.Squat, 1), settings);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("tr.op-row--current td").Count.ShouldBe(8), Patience);
        cut.FindAll("tr.op-row--current td")[6].TextContent.ShouldBe(column);
        cut.Find(".op-current .op-muted").TextContent.ShouldBe(line);
    }

    [Fact]
    public void WritesTheBenchSettingsInLowerCaseWithBlocksInCentimetres_UnderTheCurrentLifter()
    {
        // Arrange
        RackSettings settings = RackSettings.None with { BenchRackHeight = 8, BenchSafetyHeight = 4, BenchBlocksCm = 5 };
        _api.Current = State(new PlatformPosition(1, DayPart.First, Discipline.Bench, 1), settings);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-current .op-muted").TextContent.ShouldBe("Statíf 8, öryggi 4, blokkir 5 cm"), Patience);
    }

    [Fact]
    public void SavesACorrectionOfAFinishedGroupsAttempt_ForThatLifter()
    {
        // Arrange
        _api.Current = State(position: new PlatformPosition(2, DayPart.First, Discipline.Squat, 1));
        IRenderedComponent<PlatformOperatorPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".op-others .op-link").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.Find(".op-others .op-link").Click();
        cut.FindAll(".op-dialog-attempt input")[1].Input("102,5");

        // Act
        cut.FindAll(".op-dialog-attempt")[1].QuerySelector("button")!.Click();

        // Assert
        cut.WaitForAssertion(() => _api.Posts.ShouldHaveSingleItem(), Patience);
        (string action, string body) = _api.Posts.Single();
        action.ShouldBe($"/meets/{Slug}/platforms/1/corrections/attempts");
        CorrectAttemptCommand command = JsonSerializer.Deserialize<CorrectAttemptCommand>(body, JsonSerializerOptions.Web)!;
        command.ShouldBe(new CorrectAttemptCommand(11, Discipline.Squat, 2, 102.5m, Good: true));
    }

    [Fact]
    public void KeepsEveryGroupCorrectable_OnceThePlatformIsFinished()
    {
        // Arrange
        _api.Current = State(position: null);

        // Act
        IRenderedComponent<PlatformOperatorPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".op-others .op-link").TextContent.ShouldBe("Breyta"), Patience);
        cut.Find(".op-others .op-link").Click();
        cut.Find(".op-dialog-context").TextContent.ShouldBe("Alda Sif, nr. 4");
        cut.FindAll(".op-dialog-actions button").Select(b => b.TextContent).ShouldBe(["Loka"]);
    }

    private static PlatformState State(PlatformPosition? position, RackSettings? lifterSettings = null)
    {
        RackSettings settings = lifterSettings ?? RackSettings.None;
        PlatformTableRow finished = new(
            11,
            4,
            "Alda Sif",
            [new PlatformAttemptCell(1, 100m, true), new PlatformAttemptCell(2, 105m, true), new PlatformAttemptCell(3, 107.5m, false)],
            RackSettings.None,
            Withdrawn: false,
            [new PlatformMarkedAttempt(Discipline.Squat, 1, 100m, true), new PlatformMarkedAttempt(Discipline.Squat, 2, 105m, true), new PlatformMarkedAttempt(Discipline.Squat, 3, 107.5m, false)]);
        PlatformTableRow lifting = new(12, 7, "Bergdís", [new PlatformAttemptCell(1, 80m, null), new PlatformAttemptCell(2, null, null), new PlatformAttemptCell(3, null, null)], settings, Withdrawn: false, []);

        return new PlatformState(
            Slug,
            "Running Meet",
            1,
            position,
            position is null ? null : new PlatformLifter(12, "Bergdís", 7, 80m, IsWeightGiven: false, settings),
            null,
            [],
            [],
            [],
            [],
            position is null ? [] : [lifting],
            [new PlatformOtherGroup(1, DayPart.First, Discipline.Squat, [finished])],
            [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    private IRenderedComponent<PlatformOperatorPage> Render() =>
        _context.Render<PlatformOperatorPage>(parameters => parameters
            .Add(p => p.Slug, Slug)
            .Add(p => p.Number, 1));

    // Opens the platform's stream with one state and keeps it open; records every press.
    private sealed class PlatformApi : HttpMessageHandler
    {
        private readonly ConcurrentQueue<PushStream> _streams = new();

        internal PlatformState? Current { get; set; }

        internal ConcurrentQueue<(string Action, string Body)> Posts { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (path == $"/meets/{Slug}/platforms/1/stream")
            {
                PushStream stream = new();
                _streams.Enqueue(stream);
                stream.Push($"event: state\ndata: {JsonSerializer.Serialize(Current, JsonSerializerOptions.Web)}\n\n");
                StreamContent content = new(stream);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }

            if (request.Method == HttpMethod.Post)
            {
                Posts.Enqueue((path, await request.Content!.ReadAsStringAsync(cancellationToken)));
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        protected override void Dispose(bool disposing)
        {
            foreach (PushStream stream in _streams)
            {
                stream.End();
            }

            base.Dispose(disposing);
        }
    }
}
