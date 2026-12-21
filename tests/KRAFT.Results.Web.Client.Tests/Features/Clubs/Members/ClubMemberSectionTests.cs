using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs.Components.Members;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs.Members;

public sealed class ClubMemberSectionTests : IDisposable
{
    private const int ActiveFromYear = 2025;

    private readonly BunitContext _context = new();

    public ClubMemberSectionTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [Fact]
    public void Heading_ShowsTotalMemberCount()
    {
        // Act
        IRenderedComponent<ClubMemberSection> cut = Render(
            [Active("Anna Jónsdóttir"), Other("Bjarni Ólafsson"), Other("Dóra Sigurðardóttir")]);

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Meðlimir (3)");
    }

    [Fact]
    public void ActiveGroup_ShowsCountCaptionAndActiveMembers()
    {
        // Act
        IRenderedComponent<ClubMemberSection> cut = Render(
            [Active("Anna Jónsdóttir"), Active("Gunnar Jónsson"), Other("Bjarni Ólafsson")]);

        // Assert
        IElement group = cut.Find(".member-group--active");
        group.QuerySelector("h3").ShouldNotBeNull().TextContent.ShouldBe("Virkir (2) kepptu 2025 eða 2026");
        Names(group).ShouldBe(["Anna Jónsdóttir", "Gunnar Jónsson"]);
    }

    [Fact]
    public void OtherGroup_IsCollapsed_WhenClubHasActiveMembers()
    {
        // Act
        IRenderedComponent<ClubMemberSection> cut = Render([Active("Anna Jónsdóttir"), Other("Bjarni Ólafsson")]);

        // Assert
        IElement group = cut.Find(".member-group--others");
        IElement toggle = group.QuerySelector("button").ShouldNotBeNull();
        toggle.TextContent.Trim().ShouldBe("Aðrir meðlimir (1)");
        toggle.GetAttribute("aria-expanded").ShouldBe("false");
        Names(group).ShouldBeEmpty();
    }

    [Fact]
    public void OtherGroup_IsOpen_WhenClubHasNoActiveMembers()
    {
        // Act
        IRenderedComponent<ClubMemberSection> cut = Render([Other("Bjarni Ólafsson"), Other("Dóra Sigurðardóttir")]);

        // Assert
        cut.FindAll(".member-group--active").ShouldBeEmpty();
        IElement group = cut.Find(".member-group--others");
        group.QuerySelector("button").ShouldNotBeNull().GetAttribute("aria-expanded").ShouldBe("true");
        Names(group).ShouldBe(["Bjarni Ólafsson", "Dóra Sigurðardóttir"]);
    }

    [Fact]
    public void ClickingOtherGroupToggle_ShowsAndHidesOtherMembers()
    {
        // Arrange
        IRenderedComponent<ClubMemberSection> cut = Render([Active("Anna Jónsdóttir"), Other("Bjarni Ólafsson")]);

        // Act
        cut.Find(".member-group--others button").Click();

        // Assert
        Names(cut.Find(".member-group--others")).ShouldBe(["Bjarni Ólafsson"]);
        cut.Find(".member-group--others button").GetAttribute("aria-expanded").ShouldBe("true");

        cut.Find(".member-group--others button").Click();
        Names(cut.Find(".member-group--others")).ShouldBeEmpty();
    }

    [Fact]
    public void Search_FiltersBothGroupsByNameIgnoringCase()
    {
        // Arrange
        IRenderedComponent<ClubMemberSection> cut = Render(
            [Active("Anna Jónsdóttir"), Active("Gunnar Ragnarsson"), Other("Bjarni Jónsson"), Other("Dóra Sigurðardóttir")]);

        // Act
        cut.Find("input[type='search']").Input("JÓNS");

        // Assert
        Names(cut.Find(".member-group--active")).ShouldBe(["Anna Jónsdóttir"]);
        Names(cut.Find(".member-group--others")).ShouldBe(["Bjarni Jónsson"]);
    }

    [Fact]
    public void Search_OpensOtherGroup_WhenMatchIsThere()
    {
        // Arrange
        IRenderedComponent<ClubMemberSection> cut = Render([Active("Anna Jónsdóttir"), Other("Bjarni Ólafsson")]);

        // Act
        cut.Find("input[type='search']").Input("bjarni");

        // Assert
        cut.Find(".member-group--others button").GetAttribute("aria-expanded").ShouldBe("true");
        Names(cut.Find(".member-group--others")).ShouldBe(["Bjarni Ólafsson"]);
        Names(cut.Find(".member-group--active")).ShouldBeEmpty();
    }

    [Fact]
    public void Search_KeepsGroupTotalsInHeadings()
    {
        // Arrange
        IRenderedComponent<ClubMemberSection> cut = Render(
            [Active("Anna Jónsdóttir"), Active("Gunnar Ragnarsson"), Other("Bjarni Ólafsson")]);

        // Act
        cut.Find("input[type='search']").Input("anna");

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Meðlimir (3)");
        cut.Find(".member-group--active h3").TextContent.ShouldStartWith("Virkir (2)");
        cut.Find(".member-group--others button").TextContent.Trim().ShouldBe("Aðrir meðlimir (1)");
    }

    [Fact]
    public void Search_ShowsNoMatchMessageOnly_WhenNothingMatches()
    {
        // Arrange
        IRenderedComponent<ClubMemberSection> cut = Render([Active("Anna Jónsdóttir"), Other("Bjarni Ólafsson")]);

        // Act
        cut.Find("input[type='search']").Input("zzz");

        // Assert
        cut.Find(".empty-state").TextContent.ShouldBe("Enginn meðlimur fannst.");
        cut.FindAll(".member-group").ShouldBeEmpty();
    }

    [Fact]
    public void ClearingSearch_ShowsActiveMembersAgain()
    {
        // Arrange
        IRenderedComponent<ClubMemberSection> cut = Render([Active("Anna Jónsdóttir"), Active("Gunnar Ragnarsson")]);
        cut.Find("input[type='search']").Input("anna");

        // Act
        cut.Find("input[type='search']").Input("  ");

        // Assert
        Names(cut.Find(".member-group--active")).ShouldBe(["Anna Jónsdóttir", "Gunnar Ragnarsson"]);
    }

    [Fact]
    public void ShowsNoMembersMessageWithoutSearch_WhenClubHasNoMembers()
    {
        // Act
        IRenderedComponent<ClubMemberSection> cut = Render([]);

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Meðlimir (0)");
        cut.Find(".empty-state").TextContent.ShouldBe("Engir meðlimir skráðir.");
        cut.FindAll("input[type='search']").ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static ClubMember Active(string name) =>
        new(name.ToLowerInvariant().Replace(' ', '-'), name, 1990, 3, null, ActiveFromYear + 1, true);

    private static ClubMember Other(string name) =>
        new(name.ToLowerInvariant().Replace(' ', '-'), name, 1980, 1, null, ActiveFromYear - 3, false);

    private static string[] Names(IElement group) =>
        [.. group.QuerySelectorAll(".member-name").Select(a => a.TextContent)];

    private IRenderedComponent<ClubMemberSection> Render(IReadOnlyList<ClubMember> members) =>
        _context.Render<ClubMemberSection>(parameters => parameters
            .Add(p => p.Members, members)
            .Add(p => p.ActiveFromYear, ActiveFromYear));
}
