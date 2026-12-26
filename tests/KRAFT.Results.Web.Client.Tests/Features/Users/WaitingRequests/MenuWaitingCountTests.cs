using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

public sealed class MenuWaitingCountTests : IDisposable
{
    private static readonly CurrentUser ClubAdmin = new(null, new CurrentUserClub("stjarnan", "Stjarnan"), null);
    private static readonly CurrentUser PlainUser = new(null, null, null);

    private readonly BunitContext _context = new();
    private WaitingRequestsHandler? _handler;

    [Fact]
    public void ShowsClubCount_WithItsMeaningForScreenReaders()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(2, null), null, string.Empty, []));

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Club);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("2"));
        cut.Find(".waiting-count").GetAttribute("aria-label").ShouldBe("2 beiðnir bíða");
    }

    [Fact]
    public void ShowsKraftCount_InTheSingular()
    {
        // Arrange
        Register(PlainUser, new WaitingRequestCounts(null, new WaitingRequestCount(1, null), string.Empty, []), admin: true);

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Kraft);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("1"));
        cut.Find(".waiting-count").GetAttribute("aria-label").ShouldBe("1 beiðni bíður");
    }

    [Fact]
    public void ShowsNothing_WhenNothingWaits()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(0, null), null, string.Empty, []));

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Club);

        // Assert
        cut.WaitForAssertion(() => _handler!.WaitingRequestsAsked.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNothing_WhenTheCountFails()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(2, null), null, string.Empty, []), fails: true);

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Club);

        // Assert
        cut.WaitForAssertion(() => _handler!.WaitingRequestsAsked.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoClubCount_ForUserWhoIsNoKindOfAdmin()
    {
        // Arrange
        Register(PlainUser, new WaitingRequestCounts(null, null, string.Empty, []));

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Club);

        // Assert
        cut.WaitForAssertion(() => _handler!.WaitingRequestsAsked.ShouldBe(1));
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsAnswerCount_WithItsMeaningForScreenReaders()
    {
        // Arrange
        UnseenAnswer answer = new(UnseenAnswerKind.ClaimRejected, null, null, null, null, null, null, null, "jon-jonsson", "Jón Jónsson");
        Register(PlainUser, new WaitingRequestCounts(null, null, string.Empty, [answer, answer with { AthleteSlug = "anna" }]));

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Answers);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("2"));
        cut.Find(".waiting-count").GetAttribute("aria-label").ShouldBe("2 ný svör");
    }

    [Fact]
    public void NeverAsks_ForVisitor()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(2, null), null, string.Empty, []), signedIn: false);

        // Act
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Club);

        // Assert
        _handler!.Paths.ShouldNotContain("/users/me/waiting-requests");
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void Refreshes_WhenAPageIsOpened()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(2, null), null, string.Empty, []));
        IRenderedComponent<MenuWaitingCount> cut = RenderCount(WaitingRequestKind.Club);
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("2"));
        _handler!.Counts = new WaitingRequestCounts(new WaitingRequestCount(1, null), null, string.Empty, []);

        // Act
        _context.Services.GetRequiredService<NavigationManager>().NavigateTo("/my-club");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".waiting-count").TextContent.ShouldBe("1"));
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private IRenderedComponent<MenuWaitingCount> RenderCount(WaitingRequestKind kind) =>
        _context.Render<MenuWaitingCount>(parameters => parameters.Add(p => p.Kind, kind));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUser me, WaitingRequestCounts counts, bool admin = false, bool fails = false, bool signedIn = true)
    {
        _handler = new WaitingRequestsHandler(me) { Counts = counts, Fails = fails };
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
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
