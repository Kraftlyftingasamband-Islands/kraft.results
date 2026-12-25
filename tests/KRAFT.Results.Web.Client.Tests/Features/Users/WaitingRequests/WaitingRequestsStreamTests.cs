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
    private static readonly CurrentUser ClubAdmin = new(null, new CurrentUserClub("stjarnan", "Stjarnan"));
    private static readonly CurrentUser PlainUser = new(null, null);

    // The stream runs in the background, which a busy machine can slow beyond bUnit's one-second default.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private static readonly WaitingRequestCounts Two = new(new WaitingRequestCount(2, null), null);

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
        cut.WaitForAssertion(() => _handler!.Streams.Count.ShouldBe(1), Patience);

        // Act
        _handler!.Latest.Send(new WaitingRequestCounts(new WaitingRequestCount(3, null), null));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("3"), Patience);
    }

    [Fact]
    public void OpensTheStream_ForGlobalAdmin()
    {
        // Arrange
        Register(PlainUser, admin: true);

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();

        // Assert
        cut.WaitForAssertion(() => _handler!.Streams.Count.ShouldBe(1), Patience);
    }

    [Fact]
    public async Task OpensNoStream_ForUserWhoIsNoKindOfAdmin()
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
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        cut.WaitForAssertion(() => _handler!.Streams.Count.ShouldBe(1), Patience);

        // Act
        _handler!.Latest.Body.Drop();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(0.7));
        int beforeFirstDelay = _handler.StreamsAsked;
        _clock.Advance(TimeSpan.FromSeconds(0.6));
        cut.WaitForAssertion(() => _handler.Streams.Count.ShouldBe(2), Patience);
        _handler.Latest.Body.End();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(1.5));
        int beforeSecondDelay = _handler.StreamsAsked;
        _clock.Advance(TimeSpan.FromSeconds(1));

        // Assert
        beforeFirstDelay.ShouldBe(1);
        beforeSecondDelay.ShouldBe(2);
        cut.WaitForAssertion(() => _handler.Streams.Count.ShouldBe(3), Patience);
    }

    [Fact]
    public void ReconnectDelay_StartsOver_AfterAnEventArrives()
    {
        // Arrange
        Register(ClubAdmin);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        cut.WaitForAssertion(() => _handler!.Streams.Count.ShouldBe(1), Patience);
        _handler!.Latest.Body.Drop();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(1.3));
        cut.WaitForAssertion(() => _handler.Streams.Count.ShouldBe(2), Patience);
        _handler.Latest.Send(new WaitingRequestCounts(new WaitingRequestCount(4, null), null));
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("4"), Patience);

        // Act
        _handler.Latest.Body.Drop();
        AdvanceOnceWaiting(TimeSpan.FromSeconds(1.3));

        // Assert
        cut.WaitForAssertion(() => _handler.Streams.Count.ShouldBe(3), Patience);
    }

    [Fact]
    public void StopsReconnecting_WhenTheStreamIsRefused()
    {
        // Arrange
        Register(ClubAdmin, streamStatus: HttpStatusCode.Unauthorized);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        cut.WaitForAssertion(() => _handler!.StreamsAsked.ShouldBe(1), Patience);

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
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        cut.WaitForAssertion(() => _handler!.StreamsAsked.ShouldBe(1), Patience);
        _handler!.StreamStatus = HttpStatusCode.OK;

        // Act
        _context.Services.GetRequiredService<NavigationManager>().NavigateTo("/my-club");

        // Assert
        cut.WaitForAssertion(() => _handler.Streams.Count.ShouldBe(1), Patience);
    }

    [Fact]
    public void ClosesTheStream_WhenDisposed()
    {
        // Arrange
        Register(ClubAdmin);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        cut.WaitForAssertion(() => _handler!.Streams.Count.ShouldBe(1), Patience);

        // Act
        _context.Services.GetRequiredService<WaitingRequestsState>().Dispose();

        // Assert
        cut.WaitForAssertion(() => _handler!.Latest.Body.IsClosed.ShouldBeTrue(), Patience);
    }

    [Fact]
    public async Task OlderAnswer_DoesNotOverwriteNewerStreamNumbers()
    {
        // Arrange
        Register(ClubAdmin);
        IRenderedComponent<MenuWaitingCount> cut = RenderCount();
        await cut.WaitForAssertionAsync(() => _handler!.Streams.Count.ShouldBe(1), Patience);
        TaskCompletionSource hold = new();
        _handler!.HoldCounts = hold.Task;
        _handler.Counts = new WaitingRequestCounts(new WaitingRequestCount(1, null), null);
        WaitingRequestsState state = _context.Services.GetRequiredService<WaitingRequestsState>();
        Task olderAnswer = state.RefreshAsync();
        _handler.Latest.Send(new WaitingRequestCounts(new WaitingRequestCount(5, null), null));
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
    private void Register(CurrentUser me, bool admin = false, bool signedIn = true, HttpStatusCode streamStatus = HttpStatusCode.OK)
    {
        _handler = new StreamingWaitingRequestsHandler(me) { Counts = Two, StreamStatus = streamStatus };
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
