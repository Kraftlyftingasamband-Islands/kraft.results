using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Web.Client.Features.Meets;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Live;

// The page of an ongoing meet kept live over the shared meet feed.
public sealed class MeetDetailsPageLiveTests : IDisposable
{
    private const string Page = "page";
    private const string Feed = "feed";
    private const string MeetPath = "/meets/" + LiveMeetHandler.Slug;
    private const string ParticipationsPath = MeetPath + "/participations";
    private const string ChangedEvent = "event: changed\ndata: " + LiveMeetHandler.Slug + "\n\n";

    // The feed runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);

    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _clock = new();
    private readonly LiveMeetHandler _handler = new();

    public void Dispose()
    {
        _context.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public void ShowsTheLiveTagFirstAndTheCountSuffix_ForAnOngoingMeet()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-header-tags .meet-tag").TextContent.ShouldBe("Í beinni"), Patience);
        cut.Find(".meet-tag--live").ShouldNotBeNull();
        cut.Find(".results-count").TextContent.ShouldBe("1 keppandi · Uppfærist sjálfkrafa");
    }

    [Fact]
    public void OpensNoStreamAndShowsNoLiveMarks_ForAMeetThatIsNotOngoing()
    {
        // Arrange
        _handler.Meet = LiveMeetHandler.OngoingMeet() with { IsOngoing = false };
        Register();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.ShouldBe("1 keppandi"), Patience);
        cut.FindAll(".meet-tag--live").ShouldBeEmpty();
        _handler.StreamsAsked(Feed).ShouldBe(0);
    }

    [Fact]
    public void ShowsTheNewAttemptWithoutReloading_WhenTheMeetChanges()
    {
        // Arrange
        Register();
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Participations = [LiveMeetHandler.Lifter(1, "Anna Record", squat: 145m)];

        // Act
        SendChange();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
        _handler.Reads(Page, MeetPath).ShouldBe(1);
        _handler.Reads(Feed, ParticipationsPath).ShouldBe(1);
    }

    [Fact]
    public void KeepsTheChosenFilter_WhenTheMeetChanges()
    {
        // Arrange
        _handler.Participations =
        [
            LiveMeetHandler.Lifter(1, "Anna Record", squat: 140m),
            LiveMeetHandler.Lifter(2, "Jón Record", squat: 200m, gender: "Karlar"),
        ];
        Register();
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(navigation.GetUriWithQueryParameter("gender", "f"));
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Participations = [.. _handler.Participations, LiveMeetHandler.Lifter(3, "Birna Test", squat: 120m)];

        // Act
        SendChange();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-count").TextContent.ShouldBe("2 af 3 keppendum · Uppfærist sjálfkrafa"), Patience);
        cut.FindAll(".results-table .result-name").Select(n => n.TextContent).ShouldBe(["Anna Record", "Birna Test"]);
    }

    [Fact]
    public void HighlightsOnlyTheChangedRow_ForFiveSeconds()
    {
        // Arrange
        _handler.Participations =
        [
            LiveMeetHandler.Lifter(1, "Anna Record", squat: 140m),
            LiveMeetHandler.Lifter(2, "Birna Test", squat: 120m),
        ];
        Register();
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Participations = [_handler.Participations[0], LiveMeetHandler.Lifter(2, "Birna Test", squat: 125m)];
        SendChange();
        cut.WaitForAssertion(() => cut.FindAll(".results-table tr.row-changed .result-name").Select(n => n.TextContent).ShouldBe(["Birna Test"]), Patience);
        cut.FindAll(".results-list li.row-changed").Count.ShouldBe(1);

        // Act
        _clock.Advance(TimeSpan.FromSeconds(5));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".row-changed").ShouldBeEmpty(), Patience);
    }

    [Fact]
    public void HighlightsNoRow_OnTheFirstLoad()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();

        // Assert
        cut.FindAll(".row-changed").ShouldBeEmpty();
    }

    [Fact]
    public void ReadsAgainWithTheirOwnClient_ForAnAdmin()
    {
        // Arrange
        Register(role: "Admin");
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Participations = [LiveMeetHandler.Lifter(1, "Anna Record", squat: 145m)];

        // Act
        SendChange();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
        _handler.Reads(Page, MeetPath).ShouldBe(2);
    }

    [Fact]
    public void KeepsBodyWeightsWithheldFromTheSharedRead_ForAMeetOperator()
    {
        // Arrange
        Register(role: "MeetOperator");
        _handler.WithholdsBodyWeightFrom = Feed;
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Participations = [LiveMeetHandler.Lifter(1, "Anna Record", squat: 145m)];

        // Act
        SendChange();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
        cut.Find(".results-table .result-meta").TextContent.ShouldBe("1995 · 62,50 kg");
        _handler.Reads(Page, MeetPath).ShouldBe(2);
    }

    [Fact]
    public void GetsTheSharedRead_ForASignedInUserWhoDoesNotManageMeets()
    {
        // Arrange
        Register(role: "Editor");
        _handler.WithholdsBodyWeightFrom = Feed;
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();

        // Act
        SendChange();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table .result-meta").TextContent.ShouldBe("1995"), Patience);
        _handler.Reads(Page, MeetPath).ShouldBe(1);
    }

    [Fact]
    public void KeepsUnpublishedResultsFromAMeetOperator_WhenTheyReadAgain()
    {
        // Arrange
        _handler.Meet = LiveMeetHandler.OngoingMeet() with { PublishedResults = false };
        Register(role: "MeetOperator");
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();

        // Act
        SendChange();

        // Assert
        WaitUntil(() => _handler.Reads(Page, ParticipationsPath) == 2);
        cut.WaitForAssertion(() => cut.Find(".meet-message").TextContent.ShouldBe("Úrslit hafa ekki verið birt."), Patience);
        cut.FindAll(".results-table").ShouldBeEmpty();
    }

    [Fact]
    public void DropsTheLiveMarksAndTheStream_WhenTheMeetIsNoLongerOngoing()
    {
        // Arrange
        Register();
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Meet = LiveMeetHandler.OngoingMeet() with { IsOngoing = false };

        // Act
        SendChange();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".meet-tag--live").ShouldBeEmpty(), Patience);
        cut.Find(".results-count").TextContent.ShouldBe("1 keppandi");
        cut.Find(".results-table .pill").TextContent.Trim().ShouldBe("140,0");
        WaitUntil(() => _handler.Latest.IsClosed);
    }

    [Fact]
    public void OpensOneStreamAndReadsOnce_ForTwoPagesOfTheMeet()
    {
        // Arrange
        Register();
        IRenderedComponent<MeetDetailsPage> first = RenderOpenPage();
        IRenderedComponent<MeetDetailsPage> second = RenderPage();
        second.WaitForAssertion(() => second.Find(".meet-tag--live").ShouldNotBeNull(), Patience);
        _handler.Participations = [LiveMeetHandler.Lifter(1, "Anna Record", squat: 145m)];

        // Act
        SendChange();

        // Assert
        first.WaitForAssertion(() => first.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
        second.WaitForAssertion(() => second.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
        _handler.StreamsAsked(Feed).ShouldBe(1);
        _handler.Reads(Feed, ParticipationsPath).ShouldBe(1);
    }

    [Fact]
    public void SharesOneRead_ForChangesWithinOneSecond()
    {
        // Arrange
        Register();
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Participations = [LiveMeetHandler.Lifter(1, "Anna Record", squat: 145m)];
        _handler.Latest.Push(ChangedEvent);

        // Act
        SendChange();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
        _handler.Reads(Feed, ParticipationsPath).ShouldBe(1);
    }

    [Fact]
    public void ReadsAtLeastEveryFiveMinutes_WithoutAnyEvent()
    {
        // Arrange
        Register();
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        _handler.Participations = [LiveMeetHandler.Lifter(1, "Anna Record", squat: 145m)];

        // Act
        _clock.Advance(TimeSpan.FromMinutes(5));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
    }

    [Fact]
    public void ReconnectsAndReadsAgain_WhenTheStreamDrops()
    {
        // Arrange
        Register();
        IRenderedComponent<MeetDetailsPage> cut = RenderOpenPage();
        int timers = _clock.ActiveTimerCount;
        _handler.Latest.Drop();
        WaitUntil(() => _clock.ActiveTimerCount > timers);
        _clock.Advance(TimeSpan.FromSeconds(2));
        WaitUntil(() => _handler.Streams.Count == 2);
        _handler.Participations = [LiveMeetHandler.Lifter(1, "Anna Record", squat: 145m)];

        // Act
        SendChange("connected");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".results-table .pill").TextContent.Trim().ShouldBe("145,0"), Patience);
    }

    [Fact]
    public async Task ClosesTheStream_WhenTheLastPageLeaves()
    {
        // Arrange
        Register();
        RenderOpenPage();

        // Act
        await _context.DisposeComponentsAsync();

        // Assert
        WaitUntil(() => _handler.Latest.IsClosed);
    }

    private static void WaitUntil(Func<bool> condition) =>
        SpinWait.SpinUntil(condition, Patience).ShouldBeTrue();

    // Pushes an event and lets the merge window pass once the feed waits in it.
    private void SendChange(string eventType = "changed")
    {
        int timers = _clock.ActiveTimerCount;
        _handler.Latest.Push($"event: {eventType}\ndata: {LiveMeetHandler.Slug}\n\n");
        WaitUntil(() => _clock.ActiveTimerCount > timers);
        _clock.Advance(MergeWindow);
    }

    private IRenderedComponent<MeetDetailsPage> RenderPage() =>
        _context.Render<MeetDetailsPage>(parameters => parameters.Add(p => p.Slug, LiveMeetHandler.Slug));

    // A page shown and watching, with the feed's stream open and its periodic read waiting.
    private IRenderedComponent<MeetDetailsPage> RenderOpenPage()
    {
        IRenderedComponent<MeetDetailsPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".meet-tag--live").ShouldNotBeNull(), Patience);
        WaitUntil(() => _handler.Streams.Count == 1 && _clock.ActiveTimerCount >= 1);
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The clients and the feed are disposed by the DI container.")]
    private void Register(string? role = null)
    {
        HttpClient pageClient = new(_handler, disposeHandler: false) { BaseAddress = new Uri("http://localhost") };
        pageClient.DefaultRequestHeaders.Add(LiveMeetHandler.ClientHeader, Page);
        HttpClient feedClient = new(_handler, disposeHandler: false) { BaseAddress = new Uri("http://localhost") };
        feedClient.DefaultRequestHeaders.Add(LiveMeetHandler.ClientHeader, Feed);

        _context.Services.AddSingleton(pageClient);
        _context.Services.AddSingleton<TimeProvider>(_clock);
        _context.Services.AddSingleton(new LiveMeetFeed(feedClient, _clock));
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _context.Services.AddScoped<MyAthleteState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (role is not null)
        {
            authorization.SetAuthorized("user").SetRoles(role);
        }

        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }
}
