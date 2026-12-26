using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users.WaitingRequests;

public sealed class WaitingRequestNoticesTests : IDisposable
{
    private static readonly CurrentUser ClubAdmin = new(null, new CurrentUserClub("stjarnan", "Stjarnan"), null);
    private static readonly CurrentUser Lifter = new(new CurrentUserAthlete("anna-jonsdottir", "Anna Jónsdóttir"), null, null);

    private readonly BunitContext _context = new();
    private WaitingRequestsHandler? _handler;

    [Fact]
    public void ClubNotice_GivesCountNextDeadlineAndLinkToMittFelag()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(2, new DateOnly(2027, 1, 16)), null, string.Empty, []));

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-notice").Count.ShouldBe(1));
        IElement notice = cut.Find(".waiting-notice");
        notice.QuerySelector(".waiting-notice-title")!.TextContent.ShouldBe("2 beiðnir bíða svars í þínu félagi");
        notice.QuerySelector(".waiting-notice-deadline")!.TextContent.ShouldBe("Sú næsta rennur út 16.01.2027");
        IElement link = notice.QuerySelector("a")!;
        link.TextContent.ShouldBe("Mitt félag");
        link.GetAttribute("href").ShouldBe("/my-club");
        notice.QuerySelectorAll("button").ShouldBeEmpty();
    }

    [Fact]
    public void ClubNotice_InTheSingular_WithoutDeadline_WhenOnlyClaimsWait()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(1, null), null, string.Empty, []));

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-notice").Count.ShouldBe(1));
        cut.Find(".waiting-notice-title").TextContent.ShouldBe("1 beiðni bíður svars í þínu félagi");
        cut.FindAll(".waiting-notice-deadline").ShouldBeEmpty();
    }

    [Fact]
    public void KraftNotice_GivesCountNextDeadlineAndLinkToBeidnir()
    {
        // Arrange
        Register(new CurrentUser(null, null, null), new WaitingRequestCounts(null, new WaitingRequestCount(3, new DateOnly(2027, 2, 1)), string.Empty, []), admin: true);

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-notice").Count.ShouldBe(1));
        cut.Find(".waiting-notice-title").TextContent.ShouldBe("3 beiðnir bíða svars frá KRAFT");
        cut.Find(".waiting-notice-deadline").TextContent.ShouldBe("Sú næsta rennur út 01.02.2027");
        cut.Find(".waiting-notice a").GetAttribute("href").ShouldBe("/claims");
        cut.Find(".waiting-notice a").TextContent.ShouldBe("Beiðnir");
    }

    [Fact]
    public void ShowsBothNotices_ForGlobalAdminWhoAdministersClub()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(2, null), new WaitingRequestCount(1, null), string.Empty, []), admin: true);

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-notice-title").Select(t => t.TextContent).ShouldBe(
        [
            "2 beiðnir bíða svars í þínu félagi",
            "1 beiðni bíður svars frá KRAFT",
        ]));
    }

    [Fact]
    public void ShowsNoNotice_WhenNothingWaits()
    {
        // Arrange
        Register(ClubAdmin, new WaitingRequestCounts(new WaitingRequestCount(0, null), new WaitingRequestCount(0, null), string.Empty, []), admin: true);

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => _handler!.WaitingRequestsAsked.ShouldBe(1));
        cut.FindAll(".waiting-notice").ShouldBeEmpty();
    }

    [Fact]
    public void AnswerNotice_NamesTheMeet_AndLinksToMinarSkraningar()
    {
        // Arrange
        UnseenAnswer declined = new(UnseenAnswerKind.Declined, "opid-2027", "Opið mót", new DateOnly(2027, 2, 13), "Opinn flokkur", "69", "Liðið er fullt", null, "anna-jonsdottir", null);
        Register(Lifter, new WaitingRequestCounts(null, null, string.Empty, [declined]));

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-notice").Count.ShouldBe(1));
        IElement notice = cut.Find(".waiting-notice");
        notice.QuerySelector(".waiting-notice-title")!.TextContent.ShouldBe("Félagið hafnaði beiðni þinni");
        notice.QuerySelector(".waiting-notice-deadline")!.TextContent.ShouldBe("Opið mót, 13.02.2027 · Liðið er fullt");
        IElement link = notice.QuerySelector("a")!;
        link.TextContent.ShouldBe("Mínar skráningar");
        link.GetAttribute("href").ShouldBe("/athletes/anna-jonsdottir");
    }

    [Fact]
    public void RejectedClaimNotice_LinksToTheClaimedAthlete()
    {
        // Arrange
        UnseenAnswer rejected = new(UnseenAnswerKind.ClaimRejected, null, null, null, null, null, null, null, "jon-jonsson", "Jón Jónsson");
        Register(new CurrentUser(null, null, null), new WaitingRequestCounts(null, null, string.Empty, [rejected]));

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-notice").Count.ShouldBe(1));
        cut.Find(".waiting-notice-title").TextContent.ShouldBe("Beiðni þinni um að vera Jón Jónsson var hafnað");
        cut.FindAll(".waiting-notice-deadline").ShouldBeEmpty();
        cut.Find(".waiting-notice a").GetAttribute("href").ShouldBe("/athletes/jon-jonsson");
    }

    [Fact]
    public void AdminWhoIsALifter_SeesTheClubNoticeFirst_ThenTheAnswers()
    {
        // Arrange
        UnseenAnswer registered = new(UnseenAnswerKind.Registered, "bikar-2027", "Bikarmeistaramót", new DateOnly(2027, 3, 20), "Opinn flokkur", "69", null, null, "anna-jonsdottir", null);
        UnseenAnswer lapsed = new(UnseenAnswerKind.Lapsed, "opid-2027", "Opið mót", new DateOnly(2027, 2, 13), "Opinn flokkur", "69", null, new DateOnly(2027, 1, 23), "anna-jonsdottir", null);
        Register(
            new CurrentUser(new CurrentUserAthlete("anna-jonsdottir", "Anna Jónsdóttir"), new CurrentUserClub("stjarnan", "Stjarnan"), null),
            new WaitingRequestCounts(new WaitingRequestCount(1, null), null, string.Empty, [registered, lapsed]));

        // Act
        IRenderedComponent<WaitingRequestNotices> cut = _context.Render<WaitingRequestNotices>();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".waiting-notice").Count.ShouldBe(3));
        cut.FindAll(".waiting-notice-title").Select(t => t.TextContent).ShouldBe(
        [
            "1 beiðni bíður svars í þínu félagi",
            "Þú ert skráð(ur) á Bikarmeistaramót",
            "Beiðnin rann út",
        ]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(CurrentUser me, WaitingRequestCounts counts, bool admin = false)
    {
        _handler = new WaitingRequestsHandler(me) { Counts = counts };
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<WaitingRequestsState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();
        authorization.SetAuthorized("anna");

        if (admin)
        {
            authorization.SetRoles("Admin");
        }
    }
}
