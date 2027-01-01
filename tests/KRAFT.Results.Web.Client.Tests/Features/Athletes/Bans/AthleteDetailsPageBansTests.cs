using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Web.Client.Features.Athletes;
using KRAFT.Results.Web.Client.Features.Users.MyAthlete;
using KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Bans;

public sealed class AthleteDetailsPageBansTests : IDisposable
{
    private readonly BunitContext _context = new();
    private BansMockHandler? _handler;

    [Fact]
    public void ShowsBansDirectlyAfterClubHistory_ForAdmin()
    {
        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render("Admin");

        // Assert
        cut.WaitForAssertion(() => cut.Find("h2#keppnisbonn").TextContent.ShouldBe("Keppnisbönn"));
        AngleSharp.Dom.IElement bans = cut.Find(".athlete-bans");
        bans.PreviousElementSibling!.ClassList.ShouldContain("club-history-admin");
    }

    [Fact]
    public void LinksToBansAfterClubHistory_ForAdmin()
    {
        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render("Admin");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("a.section-nav-link").Select(a => (a.TextContent.Trim(), a.GetAttribute("href"))).ShouldBe(
        [
            ("Félög", "/athletes/test-athlete#felog"),
            ("Keppnisbönn", "/athletes/test-athlete#keppnisbonn"),
        ]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("User")]
    [InlineData("MeetOperator")]
    public void ShowsNoBansAndAsksForNone_ForAnyoneButAnAdmin(string? role)
    {
        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render(role);

        // Assert
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldBe("Test Athlete"));
        cut.Markup.ShouldNotContain("keppnisbonn");
        cut.Markup.ShouldNotContain("Keppnisbönn");
        _handler!.ListRequestCount.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoBansAndAsksForNone_ForTheAthletesOwnUser()
    {
        // Act
        IRenderedComponent<AthleteDetailsPage> cut = Render("User", new AthleteClaimState(AthleteClaimOffer.Mine, null, null));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".not-me-action"));
        cut.Markup.ShouldNotContain("keppnisbonn");
        cut.Markup.ShouldNotContain("Keppnisbönn");
        _handler!.ListRequestCount.ShouldBe(0);
    }

    [Fact]
    public void ReadsTheAthleteAgain_AfterABanIsSaved()
    {
        // Arrange
        IRenderedComponent<AthleteDetailsPage> cut = Render("Admin");
        cut.WaitForAssertion(() => cut.Find(".bans-empty"));
        cut.Find("#add-ban").Click();
        cut.Find("#ban-dialog-from").Change("2026-03-01");
        cut.Find("#ban-dialog-to").Change("2026-04-01");

        // Act
        cut.Find("#ban-dialog form").Submit();

        // Assert
        Eventually.Assert(() => _handler!.AthleteRequestCount.ShouldBe(2));
        _handler!.ListRequestCount.ShouldBe(2);
    }

    public void Dispose()
    {
        _handler?.Dispose();
        _context.Dispose();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private IRenderedComponent<AthleteDetailsPage> Render(string? role, AthleteClaimState? claimState = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _handler = new BansMockHandler([]) { ClaimState = claimState ?? AthleteClaimState.NotOffered };
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build());
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.Services.AddScoped<MyAthleteState>();
        _context.Services.AddScoped<WaitingRequestsState>();
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (role is not null)
        {
            authorization.SetAuthorized("test-athlete");
            authorization.SetRoles(role);
        }

        return _context.Render<AthleteDetailsPage>(p => p.Add(c => c.Slug, "test-athlete"));
    }
}
