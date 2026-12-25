using System.Net;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

// The numbers kept live over the waiting-requests stream.
public sealed class WaitingRequestsStreamTests : IDisposable
{
    private static readonly CurrentUser ClubAdmin = new(null, new CurrentUserClub("stjarnan", "Stjarnan"), null);
    private static readonly CurrentUser PlainUser = new(null, null, null);

    // The stream runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly UnseenAnswer RejectedClaim = new(UnseenAnswerKind.ClaimRejected, null, null, null, null, null, null, null, "jon-jonsson", "Jón Jónsson");
    private static readonly WaitingRequestCounts Two = new(new WaitingRequestCount(2, null), null, "r1", []);

    private readonly BunitContext _context = new();
    private readonly ManualTimeProvider _clock = new();
    private StreamingWaitingRequestsHandler? _handler;

    [Fact]
    public void UpdatesTheNumber_WhenTheStreamSendsNewNumbers()
    {
        // Arrange
        Register(ClubAdmin);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("2"), Patience);
        WaitUntil(() => _handler!.Streams.Count == 1);

        // Act
        _handler!.Latest.Send(new WaitingRequestCounts(new WaitingRequestCount(3, null), null, string.Empty, []));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("3"), Patience);
    }

    [Fact]
    public void RaisesChanged_WhenWhatWaitsChangesButTheNumbersDoNot()
    {
        // Arrange
        Register(ClubAdmin);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("2"), Patience);
        WaitUntil(() => _handler!.Streams.Count == 1);
        WaitingRequestsState state = _context.Services.GetRequiredService<WaitingRequestsState>();
        int changes = 0;
        state.WaitingSetChanged += (_, _) => Interlocked.Increment(ref changes);

        // Act
        _handler!.Latest.Send(Two with { Revision = "r2" });

        // Assert
        WaitUntil(() => Volatile.Read(ref changes) == 1);
        state.Counts!.Revision.ShouldBe("r2");
    }

    [Fact]
    public void OpensTheStream_ForGlobalAdmin()
    {
        // Arrange
        Register(PlainUser, admin: true);

        // Act
        RenderCount();

        // Assert
        WaitUntil(() => _handler!.Streams.Count == 1);
    }

    [Fact]
    public async Task OpensNoStream_ForUserWhoIsNoKindOfAdminAndHasNoAthleteClaimOrAnswer()
    {
        // Arrange
        Register(PlainUser);

        // Act
        RenderCount();

        // Assert
        await LoadedAsync();
        _handler!.StreamsAsked.ShouldBe(0);
    }

    [Fact]
    public void OpensTheStream_ForLinkedAthlete()
    {
        // Arrange
        Register(new CurrentUser(new CurrentUserAthlete("anna-jonsdottir", "Anna Jónsdóttir"), null, null));

        // Act
        RenderCount();

        // Assert
        WaitUntil(() => _handler!.Streams.Count == 1);
    }

    [Fact]
    public void OpensTheStream_ForUserWithAWaitingClaim()
    {
        // Arrange
        Register(new CurrentUser(null, null, new CurrentUserClaim("anna-jonsdottir", "Anna Jónsdóttir", true)));

        // Act
        RenderCount();

        // Assert
        WaitUntil(() => _handler!.Streams.Count == 1);
    }

    [Fact]
    public void OpensTheStream_ForUserWithUnseenAnswers()
    {
        // Arrange
        Register(PlainUser, counts: Two with { Answers = [RejectedClaim] });

        // Act
        RenderCount();

        // Assert
        WaitUntil(() => _handler!.Streams.Count == 1);
    }

    [Fact]
    public async Task Total_CountsTheUnseenAnswers()
    {
        // Arrange
        Register(PlainUser, counts: Two with { Answers = [RejectedClaim] });

        // Act
        RenderCount();

        // Assert
        await LoadedAsync();
        _context.Services.GetRequiredService<WaitingRequestsState>().Total.ShouldBe(3);
    }

    [Fact]
    public void ReloadsTheUser_WhenAnApprovedClaimArrives()
    {
        // Arrange
        Register(new CurrentUser(null, null, new CurrentUserClaim("anna-jonsdottir", "Anna Jónsdóttir", true)));
        RenderCount();
        WaitUntil(() => _handler!.Streams.Count == 1);
        int asked = _handler!.MeAsked;

        // Act
        _handler.Latest.Send(Two with { Answers = [RejectedClaim with { Kind = UnseenAnswerKind.ClaimApproved }] });

        // Assert
        WaitUntil(() => _handler.MeAsked == asked + 1);
    }

    [Fact]
    public async Task MarkingAnswersSeen_TellsTheServer_AndReadsTheNumbersAgain()
    {
        // Arrange
        Register(PlainUser, counts: Two with { Answers = [RejectedClaim] });
        RenderCount();
        await LoadedAsync();
        WaitingRequestsState state = _context.Services.GetRequiredService<WaitingRequestsState>();
        _handler!.Counts = Two;

        // Act
        await state.MarkAnswersSeenAsync();

        // Assert
        _handler.AnswersSeenPosted.ShouldBe(1);
        state.Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpeningTheClaimedAthletesPage_MarksTheClaimAnswerSeen()
    {
        // Arrange
        Register(PlainUser, counts: Two with { Answers = [RejectedClaim] });
        RenderCount();
        WaitingRequestsState state = _context.Services.GetRequiredService<WaitingRequestsState>();

        // Act
        await state.MarkClaimAnswerSeenAsync(RejectedClaim.AthleteSlug!);

        // Assert
        _handler!.AnswersSeenPosted.ShouldBe(1);
    }

    [Fact]
    public async Task OpeningAnotherAthletesPage_LeavesTheClaimAnswerUnseen()
    {
        // Arrange
        Register(PlainUser, counts: Two with { Answers = [RejectedClaim] });
        RenderCount();
        WaitingRequestsState state = _context.Services.GetRequiredService<WaitingRequestsState>();

        // Act
        await state.MarkClaimAnswerSeenAsync("someone-else");

        // Assert
        _handler!.AnswersSeenPosted.ShouldBe(0);
    }

    [Fact]
    public async Task OpensNoStream_ForVisitor()
    {
        // Arrange
        Register(ClubAdmin, signedIn: false);

        // Act
        RenderCount();

        // Assert
        await LoadedAsync();
        _handler!.StreamsAsked.ShouldBe(0);
    }

    [Fact]
    public void Reconnects_AfterTheStreamDrops_WithAGrowingDelay()
    {
        // Arrange
        Register(ClubAdmin);
        RenderCount();
        WaitUntil(() => _handler!.Streams.Count == 1);

        // Act
        _handler!.Latest.Body.Drop();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(0.7));
        int beforeFirstDelay = _handler.StreamsAsked;
        _clock.Advance(TimeSpan.FromSeconds(0.6));
        WaitUntil(() => _handler.Streams.Count == 2);
        _handler.Latest.Body.End();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(1.5));
        int beforeSecondDelay = _handler.StreamsAsked;
        _clock.Advance(TimeSpan.FromSeconds(1));

        // Assert
        beforeFirstDelay.ShouldBe(1);
        beforeSecondDelay.ShouldBe(2);
        WaitUntil(() => _handler.Streams.Count == 3);
    }

    [Fact]
    public void ReconnectDelay_StartsOver_AfterAnEventArrives()
    {
        // Arrange
        Register(ClubAdmin);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        WaitUntil(() => _handler!.Streams.Count == 1);
        _handler!.Latest.Body.Drop();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(1.3));
        WaitUntil(() => _handler.Streams.Count == 2);
        _handler.Latest.Send(new WaitingRequestCounts(new WaitingRequestCount(4, null), null, string.Empty, []));
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("4"), Patience);

        // Act
        _handler.Latest.Body.Drop();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(1.3));

        // Assert
        WaitUntil(() => _handler.Streams.Count == 3);
    }

    [Fact]
    public void StopsReconnecting_WhenTheStreamIsRefused()
    {
        // Arrange
        Register(ClubAdmin, streamStatus: HttpStatusCode.Unauthorized);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        WaitUntil(() => _handler!.StreamsAsked == 1);

        // Act
        _clock.Advance(TimeSpan.FromMinutes(5));

        // Assert
        _clock.ActiveTimerCount.ShouldBe(0);
        _handler!.StreamsAsked.ShouldBe(1);
        cut.Find(".waiting-count").TextContent.ShouldBe("2");
    }

    [Fact]
    public void OpensTheStreamAgain_WhenAPageIsOpenedAfterARefusal()
    {
        // Arrange
        Register(ClubAdmin, streamStatus: HttpStatusCode.Forbidden);
        RenderCount();
        WaitUntil(() => _handler!.StreamsAsked == 1);
        _handler!.StreamStatus = HttpStatusCode.OK;

        // Act
        _context.Services.GetRequiredService<NavigationManager>().NavigateTo("/my-club");

        // Assert
        WaitUntil(() => _handler.Streams.Count == 1);
    }

    [Fact]
    public void ClosesTheStream_WhenDisposed()
    {
        // Arrange
        Register(ClubAdmin);
        RenderCount();
        WaitUntil(() => _handler!.Streams.Count == 1);

        // Act
        _context.Services.GetRequiredService<WaitingRequestsState>().Dispose();

        // Assert
        WaitUntil(() => _handler!.Latest.Body.IsClosed);
    }

    [Fact]
    public async Task OlderAnswer_DoesNotOverwriteNewerStreamNumbers()
    {
        // Arrange
        Register(ClubAdmin);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        WaitUntil(() => _handler!.Streams.Count == 1);
        TaskCompletionSource hold = new();
        _handler!.HoldCounts = hold.Task;
        _handler.Counts = new WaitingRequestCounts(new WaitingRequestCount(1, null), null, string.Empty, []);
        WaitingRequestsState state = _context.Services.GetRequiredService<WaitingRequestsState>();
        Task olderAnswer = state.RefreshAsync();
        _handler.Latest.Send(new WaitingRequestCounts(new WaitingRequestCount(5, null), null, string.Empty, []));
        await cut.WaitForAssertionAsync(() => state.Count(WaitingRequestKind.Club).ShouldBe(5), Patience);

        // Act
        hold.SetResult();
        await olderAnswer;

        // Assert
        state.Count(WaitingRequestKind.Club).ShouldBe(5);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    // The stream runs in the background and changes nothing on screen, so bUnit's render-driven waits would not check again.
    private static void WaitUntil(Func<bool> condition) =>
        SpinWait.SpinUntil(condition, Patience).ShouldBeTrue();

    private Task LoadedAsync() =>
        _context.Services.GetRequiredService<WaitingRequestsState>().EnsureLoadedAsync()
            .WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

    // Advances the clock once the stream waits to reconnect.
    private void AdvanceOnceWaiting(TimeSpan delta)
    {
        _context.Renderer.Dispatcher.InvokeAsync(() => { }).Wait();
        SpinWait.SpinUntil(() => _clock.ActiveTimerCount == 1, TimeSpan.FromSeconds(5)).ShouldBeTrue();
        _clock.Advance(delta);
    }

    private IRenderedComponent<MenuWaitingCount> RenderCount() =>
        _context.Render<MenuWaitingCount>(parameters => parameters.Add(p => p.Kind, WaitingRequestKind.Club));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUser me, bool admin = false, bool signedIn = true, HttpStatusCode streamStatus = HttpStatusCode.OK, WaitingRequestCounts? counts = null)
    {
        _handler = new StreamingWaitingRequestsHandler(me) { Counts = counts ?? Two, StreamStatus = streamStatus };
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<TimeProvider>(_clock);
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddScoped<WaitingRequestsState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (signedIn)
        {
            authorization.SetAuthorized("anna");
        }

        if (admin)
        {
            authorization.SetRoles("Admin");
        }
    }
}
