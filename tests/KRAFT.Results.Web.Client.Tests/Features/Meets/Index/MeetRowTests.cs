using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Index;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Index;

public sealed class MeetRowTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void RowIsOneLinkToTheMeet()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet());

        // Assert
        cut.FindAll("a").Count.ShouldBe(1);
        cut.Find("a.meet-row").GetAttribute("href").ShouldBe("/meets/islandsmot-2026");
    }

    [Fact]
    public void ShowsDayOfMonthLarge()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet());

        // Assert
        cut.Find(".meet-row-day").TextContent.ShouldBe("23.");
    }

    [Fact]
    public void WhenMeetHasNoEndDate_ShowsWeekdayUnderDay()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet());

        // Assert
        cut.Find(".meet-row-sub").TextContent.ShouldBe("lau.");
    }

    [Fact]
    public void WhenMeetEndsAfterItStarts_ShowsEndDateUnderDay()
    {
        // Arrange
        MeetSummary meet = MakeMeet() with { StartDate = new DateOnly(2026, 2, 9), EndDate = new DateOnly(2026, 2, 14) };

        // Act
        IRenderedComponent<MeetRow> cut = Render(meet);

        // Assert
        cut.Find(".meet-row-sub").TextContent.ShouldBe("til 14. feb.");
    }

    [Fact]
    public void ShowsTitle()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet());

        // Assert
        cut.Find(".meet-row-title").TextContent.ShouldBe("Íslandsmót í bekkpressu");
    }

    [Fact]
    public void ShowsPlace()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { Location = "FELLT NIÐUR" });

        // Assert
        cut.Find(".meet-row-place").TextContent.ShouldBe("FELLT NIÐUR");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WhenPlaceIsBlank_OmitsPlace(string? location)
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { Location = location });

        // Assert
        cut.FindAll(".meet-row-place").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Bekkpressa", true, "Bekkpressa, án búnaðar")]
    [InlineData("Kraftlyftingar", false, "Kraftlyftingar, með búnaði")]
    public void ShowsMeetTypeAndEquipment(string typeShortName, bool isClassic, string expected)
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { TypeShortName = typeShortName, IsClassic = isClassic });

        // Assert
        cut.Find(".meet-row-kind").TextContent.ShouldBe(expected);
    }

    [Fact]
    public void WhenMeetIsInternational_ShowsInternationalLabel()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { IsInternational = true });

        // Assert
        cut.Find(".meet-row-intl").TextContent.ShouldBe("Alþjóðlegt");
    }

    [Fact]
    public void WhenMeetIsDomestic_ShowsNoInternationalLabel()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet());

        // Assert
        cut.FindAll(".meet-row-intl").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, 38, "38 keppendur")]
    [InlineData(false, 21, "21 keppandi")]
    [InlineData(false, 11, "11 keppendur")]
    [InlineData(true, 15, "15 skráðir")]
    [InlineData(true, 1, "1 skráður")]
    [InlineData(true, 11, "11 skráðir")]
    public void ShowsCountInBothPlacements(bool isUpcoming, int count, string expected)
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { IsUpcoming = isUpcoming, ParticipantCount = count });

        // Assert
        cut.Find(".meet-row-count").TextContent.ShouldBe(expected);
        cut.Find(".meet-row-count-inline").TextContent.ShouldBe(expected);
    }

    [Theory]
    [InlineData(4, "4 skráðir")]
    [InlineData(1, "1 skráður")]
    public void PastMeetListingRegistrations_CountsRegistrations(int count, string expected)
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { ShowsRegistrations = true, ParticipantCount = count });

        // Assert
        cut.Find(".meet-row-count").TextContent.ShouldBe(expected);
        cut.Find(".meet-row-count-inline").TextContent.ShouldBe(expected);
    }

    [Fact]
    public void MeetOpenForRegistration_HasNoRegistrationBadge()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { IsUpcoming = true, IsRegistrationOpen = true, ParticipantCount = 0 });

        // Assert
        cut.Find("a.meet-row").ClassName.ShouldBe("meet-row");
        cut.Markup.ShouldNotContain("Skráning opin");
        cut.FindAll(".meet-row-count").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhenCountIsZero_ShowsNoCount(bool isUpcoming)
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { IsUpcoming = isUpcoming, ParticipantCount = 0 });

        // Assert
        cut.FindAll(".meet-row-count").ShouldBeEmpty();
        cut.FindAll(".meet-row-count-inline").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true, 15)]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    public void UpcomingOrEmptyMeet_IsNotDimmedAndHasNoRegistrationBadge(bool isUpcoming, int count)
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { IsUpcoming = isUpcoming, ParticipantCount = count });

        // Assert
        cut.Find("a.meet-row").ClassName.ShouldBe("meet-row");
        cut.Markup.ShouldNotContain("Skráning opin");
    }

    [Fact]
    public void WhenMeetIsOngoing_ShowsOngoingBadgeBeforeTitle()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { IsOngoing = true });

        // Assert
        cut.Find(".meet-row-title .meet-row-live").TextContent.ShouldBe("Í gangi");
    }

    [Fact]
    public void WhenMeetIsNotOngoing_ShowsNoOngoingBadge()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { IsOngoing = false });

        // Assert
        cut.FindAll(".meet-row-live").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsAgeGroupPillsAfterKind_WhenMeetIsLimited()
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { AgeGroups = MeetAgeGroups.Open | MeetAgeGroups.Juniors });

        // Assert
        AngleSharp.Dom.IElement pill = cut.Find(".meet-row-kind + .esc-pill--age-group");
        pill.TextContent.ShouldBe("Unglingar");
        string[] pills = [.. cut.FindAll(".esc-pill--age-group").Select(p => p.TextContent)];
        pills.ShouldBe(["Unglingar", "Opinn flokkur"]);
    }

    [Theory]
    [InlineData(MeetAgeGroups.Open)]
    [InlineData(MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters)]
    public void ShowsNoAgeGroupPill_WhenMeetIsOpenOnlyOrForEveryone(MeetAgeGroups ageGroups)
    {
        // Act
        IRenderedComponent<MeetRow> cut = Render(MakeMeet() with { AgeGroups = ageGroups });

        // Assert
        cut.FindAll(".esc-pill--age-group").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetSummary MakeMeet() =>
        new(
            Slug: "islandsmot-2026",
            Title: "Íslandsmót í bekkpressu",
            Location: "KFR, Reykjavík",
            StartDate: new DateOnly(2026, 5, 23),
            EndDate: null,
            Category: "Bekkpressa (stök grein)",
            TypeShortName: "Bekkpressa",
            IsClassic: true,
            IsInternational: false,
            IsUpcoming: false,
            IsOngoing: false,
            ParticipantCount: 38,
            AgeGroups: MeetAgeGroups.Open,
            IsRegistrationOpen: false,
            ShowsRegistrations: false);

    private IRenderedComponent<MeetRow> Render(MeetSummary meet) =>
        _context.Render<MeetRow>(p => p.Add(c => c.Meet, meet));
}
