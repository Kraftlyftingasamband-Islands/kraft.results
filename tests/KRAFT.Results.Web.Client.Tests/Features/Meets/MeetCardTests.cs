using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetCardTests : IDisposable
{
    private readonly BunitContext _context = new();

    public MeetCardTests()
    {
        _context.AddAuthorization();
    }

    [Fact]
    public void WhenRendered_ArticleMeetCardClassAlwaysPresent()
    {
        // Arrange
        MeetSummary meet = MakePastMeet();

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find("article.meet-card").ShouldNotBeNull();
    }

    [Fact]
    public void WhenPastMeetWithParticipants_ArticleHasNoModifier()
    {
        // Arrange
        MeetSummary meet = MakePastMeet(participantCount: 10);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.FindAll("article.meet-card--ghost").Count.ShouldBe(0);
        cut.FindAll("article.meet-card--active").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenPastMeetWithNoParticipants_HasGhostModifier()
    {
        // Arrange
        MeetSummary meet = MakePastMeet();

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find("article.meet-card--ghost").ShouldNotBeNull();
    }

    [Fact]
    public void WhenUpcomingMeetWithNoParticipants_HasGhostModifier()
    {
        // Arrange
        MeetSummary meet = MakeUpcomingMeet();

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find("article.meet-card--ghost").ShouldNotBeNull();
    }

    [Fact]
    public void WhenRegistrationIsOpen_HasActiveModifier()
    {
        // Arrange
        MeetSummary meet = MakeUpcomingMeet() with { IsRegistrationOpen = true };

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find("article.meet-card--active").ShouldNotBeNull();
    }

    [Fact]
    public void CategoryPillRendersFirst_BeforeEquipmentPill()
    {
        // Arrange
        MeetSummary meet = MakePastMeet();

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        IReadOnlyList<AngleSharp.Dom.IElement> pills = cut.FindAll(".esc-pill");
        pills.Count.ShouldBe(2);
        pills[0].ClassList.ShouldContain("esc-pill--meet-category");
        pills[1].ClassList.ShouldContain("esc-pill--equipment-classic");
    }

    [Fact]
    public void CategoryPillDisplaysCategoryText()
    {
        // Arrange
        MeetSummary meet = MakePastMeet();

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-pill--meet-category").TextContent.Trim().ShouldBe("Kraftlyftingar");
    }

    [Fact]
    public void WhenIsClassicTrue_RendersClassicEquipmentPill()
    {
        // Arrange
        MeetSummary meet = MakePastMeet();

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-pill--equipment-classic").TextContent.Trim().ShouldBe("Án búnaðar");
    }

    [Fact]
    public void WhenIsClassicFalse_RendersEquippedEquipmentPill()
    {
        // Arrange
        MeetSummary meet = new(
            Slug: "equipped-meet",
            Title: "Equipped Meet",
            Location: "Reykjavík",
            StartDate: new DateOnly(2020, 3, 15),
            EndDate: null,
            Category: "Kraftlyftingar",
            TypeShortName: "Kraftlyftingar",
            IsClassic: false,
            IsInternational: false,
            IsUpcoming: false,
            IsOngoing: false,
            ParticipantCount: 0,
            AgeGroups: MeetAgeGroups.Open,
            IsRegistrationOpen: false,
            ShowsRegistrations: false);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-pill--equipment-equipped").TextContent.Trim().ShouldBe("Með búnaði");
    }

    [Fact]
    public void WhenLocationIsNull_MetaShowsDateOnly()
    {
        // Arrange
        MeetSummary meet = new(
            Slug: "no-location",
            Title: "No Location Meet",
            Location: null,
            StartDate: new DateOnly(2020, 3, 15),
            EndDate: null,
            Category: "Kraftlyftingar",
            TypeShortName: "Kraftlyftingar",
            IsClassic: true,
            IsInternational: false,
            IsUpcoming: false,
            IsOngoing: false,
            ParticipantCount: 10,
            AgeGroups: MeetAgeGroups.Open,
            IsRegistrationOpen: false,
            ShowsRegistrations: false);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-meta").TextContent.Trim().ShouldBe("15.03.2020");
    }

    [Fact]
    public void WhenLocationIsSet_MetaShowsDateAndLocation()
    {
        // Arrange
        MeetSummary meet = MakePastMeet(participantCount: 10);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-meta").TextContent.Trim().ShouldContain("15.03.2020");
        cut.Find(".esc-meta").TextContent.Trim().ShouldContain("Reykjavík");
    }

    [Fact]
    public void WhenPastMeetWithParticipants_LabelIsKeppendur()
    {
        // Arrange
        MeetSummary meet = MakePastMeet(participantCount: 42);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-label").TextContent.Trim().ShouldBe("keppendur");
    }

    [Fact]
    public void WhenUpcomingMeetWithParticipants_LabelIsSkladir()
    {
        // Arrange
        MeetSummary meet = MakeUpcomingMeet(participantCount: 15);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-label").TextContent.Trim().ShouldBe("skráðir");
    }

    [Fact]
    public void WhenUpcomingMeetListsRegistrationsAfterDeadline_IsPlainWithoutBadge()
    {
        // Arrange
        MeetSummary meet = MakeUpcomingMeet(participantCount: 15) with { ShowsRegistrations = true };

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.FindAll("article.meet-card--active").Count.ShouldBe(0);
        cut.FindAll("article.meet-card--ghost").Count.ShouldBe(0);
        cut.FindAll(".card-status--active").Count.ShouldBe(0);
        cut.Find(".esc-label").TextContent.Trim().ShouldBe("skráðir");
    }

    [Fact]
    public void WhenUpcomingMeetHasParticipationsButRegistrationIsNotOpen_HasNoBadge()
    {
        // Arrange
        MeetSummary meet = MakeUpcomingMeet(participantCount: 15);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.FindAll("article.meet-card--active").Count.ShouldBe(0);
        cut.FindAll(".card-status--active").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenPastMeetListsRegistrations_LabelIsSkradir()
    {
        // Arrange
        MeetSummary meet = MakePastMeet(participantCount: 7) with { ShowsRegistrations = true };

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".esc-label").TextContent.Trim().ShouldBe("skráðir");
        cut.Find(".esc-value").TextContent.Trim().ShouldBe("7");
    }

    [Fact]
    public void WhenRegistrationIsOpen_RendersSkraningOpinBadgeWithoutCount()
    {
        // Arrange
        MeetSummary meet = MakeUpcomingMeet() with { IsRegistrationOpen = true };

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find(".card-status--active").TextContent.Trim().ShouldBe("Skráning opin");
        cut.FindAll(".esc-stat").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenNotActiveMeet_DoesNotRenderSkraningOpinBadge()
    {
        // Arrange
        MeetSummary meet = MakePastMeet(participantCount: 10);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.FindAll(".card-status--active").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenGhostPastMeet_TitleLinksToMeet()
    {
        MeetSummary meet = MakePastMeet(participantCount: 0);

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        cut.Find("a.esc-name").GetAttribute("href").ShouldBe($"/meets/{meet.Slug}");
        cut.FindAll("span.esc-name").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenGhostUpcomingMeet_TitleLinksToMeet()
    {
        MeetSummary meet = MakePastMeet(participantCount: 0) with { IsUpcoming = true };

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        cut.Find("a.esc-name").GetAttribute("href").ShouldBe($"/meets/{meet.Slug}");
    }

    [Fact]
    public void WhenGhost_CardIsClickable()
    {
        MeetSummary meet = MakePastMeet(participantCount: 0);

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        cut.Find("article.meet-card--ghost.card--clickable").ShouldNotBeNull();
    }

    [Fact]
    public void WhenGhost_NoStatColumn()
    {
        MeetSummary meet = MakePastMeet(participantCount: 0);

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        cut.FindAll(".esc-stat").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenGhostAdmin_NoStatColumn()
    {
        MeetSummary meet = MakePastMeet(participantCount: 0);
        _context.AddAuthorization().SetRoles("Admin");

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        cut.FindAll(".esc-stat").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenMeetHasParticipants_TitleIsLink()
    {
        // Arrange
        MeetSummary meet = MakePastMeet(participantCount: 10);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.Find("a.esc-name").ShouldNotBeNull();
        cut.FindAll("span.esc-name").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenMeetHasParticipants_IsClickable()
    {
        // Arrange
        MeetSummary meet = MakePastMeet(participantCount: 5);

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("article.card--clickable").ShouldNotBeNull();
        });
    }

    [Fact]
    public void WhenShowDateTile_RendersTileAndDropsDateFromMeta()
    {
        MeetSummary meet = MakePastMeet(participantCount: 3);

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet).Add(c => c.ShowDateTile, true));

        cut.Find("time").GetAttribute("datetime").ShouldBe(DisplayFormat.IsoDate(meet.StartDate));
        cut.Find(".esc-meta").TextContent.ShouldNotContain(DisplayFormat.Date(meet.StartDate));
    }

    [Fact]
    public void WhenShowStatIsFalse_RendersNoStatColumn()
    {
        MeetSummary meet = MakePastMeet(participantCount: 3);

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet).Add(c => c.ShowStat, false));

        cut.FindAll(".esc-stat").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenDefaults_RendersNoTileAndKeepsStatAndDateInMeta()
    {
        MeetSummary meet = MakePastMeet(participantCount: 3);

        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        cut.FindAll("time").Count.ShouldBe(0);
        cut.FindAll(".esc-stat").Count.ShouldBe(1);
        cut.Find(".esc-meta").TextContent.ShouldContain(DisplayFormat.Date(meet.StartDate));
    }

    [Fact]
    public void ShowsAgeGroupPillsAfterEquipmentPill_WhenMeetIsLimited()
    {
        // Arrange
        MeetSummary meet = MakePastMeet() with { AgeGroups = MeetAgeGroups.Masters | MeetAgeGroups.Juniors };

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        IReadOnlyList<AngleSharp.Dom.IElement> pills = cut.FindAll(".esc-pill");
        pills.Select(p => p.TextContent.Trim()).ShouldBe(["Kraftlyftingar", "Án búnaðar", "Unglingar", "Öldungar"]);
        pills[2].ClassList.ShouldContain("esc-pill--age-group");
        pills[3].ClassList.ShouldContain("esc-pill--age-group");
    }

    [Theory]
    [InlineData(MeetAgeGroups.Open)]
    [InlineData(MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters)]
    public void ShowsNoAgeGroupPill_WhenMeetIsOpenOnlyOrForEveryone(MeetAgeGroups ageGroups)
    {
        // Arrange
        MeetSummary meet = MakePastMeet() with { AgeGroups = ageGroups };

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        cut.FindAll(".esc-pill--age-group").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsOpenPillBetweenOthers_WhenMeetIsForOpenAndMasters()
    {
        // Arrange
        MeetSummary meet = MakePastMeet() with { AgeGroups = MeetAgeGroups.Masters | MeetAgeGroups.Open };

        // Act
        IRenderedComponent<MeetCard> cut = _context.Render<MeetCard>(
            p => p.Add(c => c.Meet, meet));

        // Assert
        string[] pills = [.. cut.FindAll(".esc-pill--age-group").Select(p => p.TextContent.Trim())];
        pills.ShouldBe(["Opinn flokkur", "Öldungar"]);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetSummary MakePastMeet(int participantCount = 0) =>
        new(
            Slug: "nationals-2024",
            Title: "Nationals 2024",
            Location: "Reykjavík",
            StartDate: new DateOnly(2020, 3, 15),
            EndDate: null,
            Category: "Kraftlyftingar",
            TypeShortName: "Kraftlyftingar",
            IsClassic: true,
            IsInternational: false,
            IsUpcoming: false,
            IsOngoing: false,
            ParticipantCount: participantCount,
            AgeGroups: MeetAgeGroups.Open,
            IsRegistrationOpen: false,
            ShowsRegistrations: false);

    private static MeetSummary MakeUpcomingMeet(int participantCount = 0) =>
        new(
            Slug: "nationals-2030",
            Title: "Nationals 2030",
            Location: "Reykjavík",
            StartDate: new DateOnly(2030, 3, 15),
            EndDate: null,
            Category: "Kraftlyftingar",
            TypeShortName: "Kraftlyftingar",
            IsClassic: true,
            IsInternational: false,
            IsUpcoming: true,
            IsOngoing: false,
            ParticipantCount: participantCount,
            AgeGroups: MeetAgeGroups.Open,
            IsRegistrationOpen: false,
            ShowsRegistrations: false);
}
