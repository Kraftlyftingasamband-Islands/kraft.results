using System.Reflection;

using Bunit;

using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Users;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Users;

public sealed class UserIndexTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void RequiresAdminRole()
    {
        // Arrange
        AuthorizeAttribute? attribute = typeof(UserIndex).GetCustomAttribute<AuthorizeAttribute>();

        // Act

        // Assert
        attribute.ShouldNotBeNull();
        attribute.Roles.ShouldBe("Admin");
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<UserIndex> cut = _context.Render<UserIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void AlwaysShowsCreateUserButtonInHeader()
    {
        // Arrange
        RegisterHttpClient([]);

        // Act
        IRenderedComponent<UserIndex> cut = _context.Render<UserIndex>();

        // Assert
        cut.Find("a.btn-action").ShouldNotBeNull();
        cut.Find("a.btn-action").TextContent.ShouldContain("Stofna notanda");
    }

    [Fact]
    public void ShowsUserRows_WhenUsersAreLoaded()
    {
        // Arrange
        List<UserSummary> users =
        [
            new(1, "Jon Jonsson", "jon@example.com", DateTime.Today, ["Admin"]),
            new(2, "Anna Karlsdottir", "anna@example.com", DateTime.Today, ["User"]),
        ];
        RegisterHttpClient(users);

        // Act
        IRenderedComponent<UserIndex> cut = _context.Render<UserIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".user-row").Count.ShouldBe(2);
        });
    }

    [Fact]
    public void WhenCreatedOnDateRendered_UsesDdMmYyyyFormat()
    {
        // Arrange
        List<UserSummary> users =
        [
            new(1, "Jon Jonsson", "jon@example.com", new DateTime(2026, 8, 9, 0, 0, 0, DateTimeKind.Utc), ["Admin"]),
        ];
        RegisterHttpClient(users);

        // Act
        IRenderedComponent<UserIndex> cut = _context.Render<UserIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".user-date").TextContent.ShouldBe("09.08.2026");
        });
    }

    [Fact]
    public void FiltersRowsByName_WhenSearchTextEntered()
    {
        IRenderedComponent<UserIndex> cut = RenderSample();

        cut.Find(".user-search").Input("ANNA");

        cut.FindAll(".user-row").Count.ShouldBe(1);
        cut.Find(".user-name").TextContent.ShouldBe("Anna Karlsdottir");
    }

    [Fact]
    public void FiltersRowsByEmail_WhenSearchTextEntered()
    {
        IRenderedComponent<UserIndex> cut = RenderSample();

        cut.Find(".user-search").Input("jon@");

        cut.FindAll(".user-row").Count.ShouldBe(1);
        cut.Find(".user-name").TextContent.ShouldBe("Jon Jonsson");
    }

    [Fact]
    public void FiltersRowsByRole_WhenRoleButtonClicked()
    {
        IRenderedComponent<UserIndex> cut = RenderSample();

        cut.FindAll(".filter-segment button").Single(b => b.TextContent.StartsWith("Editor", StringComparison.Ordinal)).Click();

        cut.FindAll(".user-row").Count.ShouldBe(1);
        cut.Find(".user-name").TextContent.ShouldBe("Multi Role");
    }

    [Fact]
    public void ShowsRoleCounts_CountingMultiRoleUserInEachRole()
    {
        IRenderedComponent<UserIndex> cut = RenderSample();

        string[] labels = cut.FindAll(".filter-segment button").Select(b => b.TextContent).ToArray();

        labels.ShouldBe(["Allir (3)", "Admin (2)", "Editor (1)", "User (1)"]);
    }

    [Fact]
    public void ShowsNoMatchMessage_WhenNothingMatches()
    {
        IRenderedComponent<UserIndex> cut = RenderSample();

        cut.Find(".user-search").Input("zzz");

        cut.FindAll(".user-row").ShouldBeEmpty();
        cut.Find(".user-none").TextContent.ShouldBe("Enginn notandi fannst.");
    }

    [Fact]
    public void ShowsMutedPlaceholder_WhenUserHasNoEmail()
    {
        RegisterHttpClient([new(1, "Thor Magnusson", null, DateTime.Today, ["User"])]);

        IRenderedComponent<UserIndex> cut = _context.Render<UserIndex>();

        cut.WaitForAssertion(() => cut.Find(".user-email").TextContent.ShouldBe("Ekkert netfang"));
    }

    [Fact]
    public void RowLinksToEditPage_WithInitialsAndAdminTag()
    {
        IRenderedComponent<UserIndex> cut = RenderSample();

        AngleSharp.Dom.IElement row = cut.FindAll(".user-row")[0];

        row.GetAttribute("href").ShouldBe("/users/1/edit");
        row.GetAttribute("aria-label").ShouldBe("Breyta Jon Jonsson");
        row.QuerySelector(".user-avatar")!.TextContent.ShouldBe("JJ");
        row.QuerySelector(".user-tag-admin")!.TextContent.ShouldBe("Admin");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<UserIndex> RenderSample()
    {
        RegisterHttpClient(
        [
            new(1, "Jon Jonsson", "jon@example.com", DateTime.Today, ["Admin"]),
            new(2, "Anna Karlsdottir", "anna@example.com", DateTime.Today, ["User"]),
            new(3, "Multi Role", "multi@example.com", DateTime.Today, ["Admin", "Editor"]),
        ]);
        IRenderedComponent<UserIndex> cut = _context.Render<UserIndex>();
        cut.WaitForElement(".user-row");
        return cut;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterHttpClient(List<UserSummary> users)
    {
        MockHttpMessageHandler<UserSummary> handler = new(users);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization().SetRoles("Admin");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization().SetRoles("Admin");
    }
}
