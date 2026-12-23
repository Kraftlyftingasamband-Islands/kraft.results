using System.Collections.Generic;
using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Rankings;
using KRAFT.Results.Web.Client.Features.Rankings;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Rankings;

public sealed class RankingsIndexTests : IDisposable
{
    private readonly BunitContext _context = new();
    private RankingsMockHandler _handler = null!;

    [Fact]
    public void ShowsLoadingSpinner_WhenDataIsBeingFetched()
    {
        // Arrange
        Register([], delay: true);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.Find("[role='status']").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki stigatöflur...");
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        Register([], fail: true);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void FiltersRemainVisible_WhileLoading()
    {
        // Arrange
        Register([], delay: true);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.FindAll(".rankings-filters .switch-seg").Count.ShouldBe(3);
        cut.Find(".rankings-filters select").ShouldNotBeNull();
    }

    [Fact]
    public void ShowsEmptyState_WhenNoLifterIsRanked()
    {
        // Arrange
        Register([]);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".empty-state").TextContent.ShouldBe("Engar niðurstöður fundust."));
    }

    [Fact]
    public void ShowsTopThreeAsCards_AndTheRestAsRows()
    {
        // Arrange
        Register(MakeEntries(5));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".rankings-podium-card").Count.ShouldBe(3);
            IReadOnlyList<IElement> rows = cut.FindAll("li.rankings-row");
            rows.Count.ShouldBe(2);
            rows[0].QuerySelector(".rankings-rank")!.TextContent.Trim().ShouldBe("4");
        });
    }

    [Fact]
    public void ShowsOnlyCards_WhenFewerThanThreeLifters()
    {
        // Arrange
        Register(MakeEntries(2));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".rankings-podium-card").Count.ShouldBe(2);
            cut.FindAll(".rankings-table").ShouldBeEmpty();
        });
    }

    [Fact]
    public void MedalsMarkOnlyTheThreeCards()
    {
        // Arrange
        Register(MakeEntries(6));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".medal-badge").Count.ShouldBe(3);
            cut.FindAll(".rankings-table .medal-badge").ShouldBeEmpty();
        });
    }

    [Fact]
    public void CardShowsInitials_LiftedWeightBodyWeightAndPoints()
    {
        // Arrange
        Register([Entry(1, "Kristín Lára Þórhallsdóttir", result: 575m, bodyWeight: 83.5m, points: 108.84m)]);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement card = cut.Find(".rankings-podium-card");
            card.QuerySelector(".athlete-photo-initials")!.TextContent.ShouldBe("KÞ");
            card.QuerySelector("a")!.GetAttribute("href").ShouldBe("/athletes/athlete-1");
            card.QuerySelector(".rankings-podium-lift")!.TextContent.ShouldBe("575,0 kg við 83,50 kg");
            card.QuerySelector(".rankings-podium-points")!.TextContent.ShouldBe("108,84");
            card.QuerySelector(".rankings-podium-label")!.TextContent.ShouldBe("IPF stig");
        });
    }

    [Fact]
    public void CardShowsPhoto_WhenAthleteHasOne()
    {
        // Arrange
        Register([Entry(1, "Jón Jónsson", photo: "jon.jpg")]);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find(".rankings-podium-card img").GetAttribute("src")!.ShouldEndWith("/jon.jpg?width=64&height=64&crop=auto"));
    }

    [Fact]
    public void CardLeavesOutBodyWeight_WhenUnknown()
    {
        // Arrange
        Register([Entry(1, "Jón Jónsson", result: 500m, bodyWeight: null)]);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".rankings-podium-lift").TextContent.ShouldBe("500,0 kg"));
    }

    [Fact]
    public void RowShowsRankNameClubBirthYearWeightBodyWeightMeetAndPoints()
    {
        // Arrange
        List<RankingEntry> entries = MakeEntries(3);
        entries.Add(Entry(4, "Gunnar Gunnarsson", club: "Ármann", birthYear: 1998, result: 220.5m, bodyWeight: 91.5m, points: 85.75m));
        Register(entries);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement row = cut.Find("li.rankings-row");
            row.QuerySelector(".rankings-rank")!.TextContent.Trim().ShouldBe("4");
            IElement name = row.QuerySelector(".rankings-name a")!;
            name.GetAttribute("href").ShouldBe("/athletes/athlete-4");
            name.TextContent.ShouldBe("Gunnar Gunnarsson");
            row.QuerySelector(".rankings-name small")!.TextContent.ShouldBe("Ármann · 1998");
            row.QuerySelector(".rankings-result")!.TextContent.ShouldBe("220,5");
            row.QuerySelector(".rankings-bodyweight")!.TextContent.ShouldBe("91,50");
            IElement meet = row.QuerySelector(".rankings-meet a")!;
            meet.GetAttribute("href").ShouldBe("/meets/meet-4");
            meet.TextContent.ShouldBe("Mót 4");
            row.QuerySelector(".rankings-meet small")!.TextContent.ShouldBe("15.03.2026");
            row.QuerySelector(".rankings-points")!.TextContent.ShouldBe("85,75");
        });
    }

    [Theory]
    [InlineData("Ármann", null, "Ármann")]
    [InlineData(null, 1998, "1998")]
    public void RowLeavesOutSeparator_WhenClubOrBirthYearIsMissing(string? club, int? birthYear, string expected)
    {
        // Arrange
        List<RankingEntry> entries = MakeEntries(3);
        entries.Add(Entry(4, "Gunnar Gunnarsson", club: club, birthYear: birthYear));
        Register(entries);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.Find("li.rankings-row .rankings-name small").TextContent.ShouldBe(expected));
    }

    [Fact]
    public void RowLeavesOutClubLine_WhenClubAndBirthYearAreMissing()
    {
        // Arrange
        List<RankingEntry> entries = MakeEntries(3);
        entries.Add(Entry(4, "Gunnar Gunnarsson", club: null, birthYear: null));
        Register(entries);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.Find("li.rankings-row .rankings-name").QuerySelector("small").ShouldBeNull());
    }

    [Fact]
    public void RowLeavesOutBodyWeight_WhenUnknown()
    {
        // Arrange
        List<RankingEntry> entries = MakeEntries(3);
        entries.Add(Entry(4, "Gunnar Gunnarsson", bodyWeight: null));
        Register(entries);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.Find("li.rankings-row .rankings-bodyweight").TextContent.ShouldBeEmpty());
    }

    [Fact]
    public void ShowsFirst25_AndAShowAllButton_WhenMoreAreRanked()
    {
        // Arrange
        Register(MakeEntries(30));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("li.rankings-row").Count.ShouldBe(22);
            cut.Find(".rankings-show-all").TextContent.Trim().ShouldBe("Sýna alla 30");
        });
        _handler.Requests[0].ShouldContain("page=1&pageSize=25");
    }

    [Fact]
    public void HidesShowAllButton_When25OrFewerAreRanked()
    {
        // Arrange
        Register(MakeEntries(25));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("li.rankings-row").Count.ShouldBe(22);
            cut.FindAll(".rankings-show-all").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowAll_FetchesTheRestInPagesOf100()
    {
        // Arrange
        Register(MakeEntries(130));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => cut.Find(".rankings-show-all"));

        // Act
        cut.Find(".rankings-show-all").Click();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> rows = cut.FindAll("li.rankings-row");
            rows.Count.ShouldBe(127);
            rows[^1].QuerySelector(".rankings-rank")!.TextContent.Trim().ShouldBe("130");
            cut.FindAll(".rankings-show-all").ShouldBeEmpty();
        });
        _handler.Requests.Skip(1).ShouldAllBe(r => r.Contains("pageSize=100"));
        _handler.Requests.Count.ShouldBe(3);
    }

    [Fact]
    public void HeadingNamesTheYearTheServerChose()
    {
        // Arrange
        Register(MakeEntries(1), year: 2025);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Stigatöflur 2025");
            cut.Find("select").GetAttribute("value").ShouldBe("2025");
        });
        _handler.Requests[0].ShouldNotContain("year=");
    }

    [Fact]
    public void KeepsAllYears_FromTheAddress()
    {
        // Arrange
        Register(MakeEntries(1), year: null);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?year=all");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Stigatöflur");
            cut.Find("select").GetAttribute("value").ShouldBe("all");
        });
        _handler.Requests[0].ShouldContain("year=all");
    }

    [Fact]
    public void KeepsEquipmentAll_FromTheAddress()
    {
        // Arrange
        Register(MakeEntries(1));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?equipmentType=all");

        // Assert
        cut.WaitForAssertion(() => PressedButton(cut, "Búnaður").ShouldBe("Allt"));
        _handler.Requests[0].ShouldContain("equipmentType=all");
    }

    [Fact]
    public void SendsClassicEquipment_WhenAddressHasNone()
    {
        // Arrange
        Register(MakeEntries(1));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => PressedButton(cut, "Búnaður").ShouldBe("Án búnaðar"));
        _handler.Requests[0].ShouldContain("equipmentType=classic");
    }

    [Fact]
    public void FiltersAreSegmentedButtonGroups()
    {
        // Arrange
        Register(MakeEntries(1));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        ButtonLabels(cut, "Grein").ShouldBe(["Samtala", "Hnébeygja", "Bekkpressa", "Réttstöðulyfta"]);
        ButtonLabels(cut, "Kyn").ShouldBe(["Allir", "Konur", "Karlar"]);
        ButtonLabels(cut, "Búnaður").ShouldBe(["Án búnaðar", "Með búnaði", "Allt"]);
        PressedButton(cut, "Grein").ShouldBe("Samtala");
        PressedButton(cut, "Kyn").ShouldBe("Allir");
    }

    [Fact]
    public void ChoosingEquipmentAll_PutsItInTheAddress()
    {
        // Arrange
        Register(MakeEntries(1));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Act
        Button(cut, "Búnaður", "Allt").Click();

        // Assert
        AssertAddress("/rankings?equipmentType=all");
        cut.WaitForAssertion(() => _handler.Requests[^1].ShouldContain("equipmentType=all"));
    }

    [Fact]
    public void ChoosingAllYears_PutsItInTheAddress()
    {
        // Arrange
        Register(MakeEntries(1));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Act
        cut.Find("select").Change("all");

        // Assert
        AssertAddress("/rankings?year=all");
        cut.WaitForAssertion(() => _handler.Requests[^1].ShouldContain("year=all"));
    }

    [Fact]
    public void ChoosingDefaults_DropsThemFromTheAddress()
    {
        // Arrange
        Register(MakeEntries(1));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?discipline=bench&gender=f&equipmentType=equipped");

        // Act
        Button(cut, "Grein", "Samtala").Click();
        Button(cut, "Kyn", "Allir").Click();
        Button(cut, "Búnaður", "Án búnaðar").Click();

        // Assert
        AssertAddress("/rankings");
    }

    [Fact]
    public void ChoosingTheActiveFilter_KeepsTheHeadingAndYear()
    {
        // Arrange
        Register(MakeEntries(1), year: 2025);
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldBe("Stigatöflur 2025"));

        // Act
        Button(cut, "Kyn", "Allir").Click();

        // Assert
        cut.Find("h1").TextContent.ShouldBe("Stigatöflur 2025");
        cut.Find("select").GetAttribute("value").ShouldBe("2025");
        _handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public void ShowAll_ShowsRetryMessage_WhenTheResponseCannotBeRead()
    {
        // Arrange
        Register(MakeEntries(130), brokenRest: true);
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => cut.Find(".rankings-show-all"));

        // Act
        cut.Find(".rankings-show-all").Click();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".rankings-more-error").TextContent.ShouldBe("Ekki tókst að sækja fleiri. Reyndu aftur.");
            cut.Find(".rankings-show-all").HasAttribute("disabled").ShouldBeFalse();
        });
    }

    [Fact]
    public void ChangingAFilter_CollapsesTheListTo25()
    {
        // Arrange
        Register(MakeEntries(130));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => cut.Find(".rankings-show-all"));
        cut.Find(".rankings-show-all").Click();
        cut.WaitForAssertion(() => cut.FindAll("li.rankings-row").Count.ShouldBe(127));

        // Act
        Button(cut, "Kyn", "Konur").Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("li.rankings-row").Count.ShouldBe(22));
    }

    [Theory]
    [InlineData("squat")]
    [InlineData("deadlift")]
    public void LabelsSquatAndDeadliftPointsAsShareOfTotal(string discipline)
    {
        // Arrange
        Register(MakeEntries(4));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt($"/rankings?discipline={discipline}");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".rankings-note").TextContent.ShouldBe("Hluti lyftunnar í IPF stigum samtölunnar");
            cut.Find(".rankings-podium-label").TextContent.ShouldBe("Stig úr samtölu");
            cut.Find(".rankings-row--head .rankings-points").TextContent.ShouldBe("Stig úr samtölu");
        });
    }

    [Theory]
    [InlineData("total", "Samtala")]
    [InlineData("bench", "Bekkpressa")]
    public void LabelsTotalAndBenchPointsAsIpfPoints(string discipline, string liftLabel)
    {
        // Arrange
        Register(MakeEntries(4));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt($"/rankings?discipline={discipline}");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".rankings-note").ShouldBeEmpty();
            cut.Find(".rankings-podium-label").TextContent.ShouldBe("IPF stig");
            cut.Find(".rankings-row--head .rankings-points").TextContent.ShouldBe("IPF stig");
            cut.Find(".rankings-row--head .rankings-result").TextContent.ShouldBe(liftLabel);
        });
    }

    [Fact]
    public void MarksEquippedResults_WhenEquipmentIsAll()
    {
        // Arrange
        List<RankingEntry> entries =
        [
            Entry(1, "A A", isClassic: false),
            Entry(2, "B B"),
            Entry(3, "C C"),
            Entry(4, "D D", isClassic: false),
            Entry(5, "E E"),
        ];
        Register(entries);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?equipmentType=all");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".rankings-podium-card .esc-pill--equipment-equipped").Count.ShouldBe(1);
            cut.FindAll("li.rankings-row .esc-pill--equipment-equipped").Count.ShouldBe(1);
            cut.Find(".esc-pill--equipment-equipped").TextContent.ShouldBe("Með búnaði");
        });
    }

    [Fact]
    public void DoesNotMarkEquippedResults_WhenEquipmentIsChosen()
    {
        // Arrange
        Register([Entry(1, "A A", isClassic: false)]);

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?equipmentType=equipped");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".rankings-podium-card").ShouldNotBeNull();
            cut.FindAll(".esc-pill--equipment-equipped").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsAMapPerGender()
    {
        // Arrange
        Register(MakeEntries(5), map: MapOf(("f", [2, 4]), ("m", [1, 3, 5])));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".map-card h2").Select(h => h.TextContent).ShouldBe(["Konur", "Karlar"]));
    }

    [Fact]
    public void AsksForTheMapWithTheListsFilters()
    {
        // Arrange
        Register(MakeEntries(5), map: MapOf(("m", [1, 3, 5])));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?discipline=bench&year=all&gender=m&equipmentType=equipped");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".map-card"));
        _handler.MapRequests.ShouldHaveSingleItem().ShouldBe("?discipline=bench&equipmentType=equipped&year=all&gender=m");
    }

    [Fact]
    public void AsksToChooseEquipment_InsteadOfAMap_WhenEquipmentIsAll()
    {
        // Arrange
        Register(MakeEntries(5), map: MapOf(("m", [1])));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?equipmentType=all");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".rankings-map-note").TextContent.ShouldBe("Veldu með eða án búnaðar til að sjá kortið."));
        cut.FindAll(".map-card").ShouldBeEmpty();
        _handler.MapRequests.ShouldBeEmpty();
    }

    [Fact]
    public void LeavesOutTheMap_WhenNoLifterIsPlotted()
    {
        // Arrange
        Register(MakeEntries(5));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".rankings-podium-card").Count.ShouldBe(3));
        cut.FindAll(".rankings-maps").ShouldBeEmpty();
    }

    [Fact]
    public void HighlightsTheRow_WhenItsDotIsSelected()
    {
        // Arrange
        Register(MakeEntries(6), map: MapOf(("m", [1, 2, 3, 4, 5, 6])));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => MapDot(cut, 5));

        // Act
        MapDot(cut, 5).TriggerEvent("onmouseenter", EventArgs.Empty);

        // Assert
        Row(cut, 5).ClassList.ShouldContain("rankings-row--hot");
        Row(cut, 4).ClassList.ShouldNotContain("rankings-row--hot");
    }

    [Fact]
    public void HighlightsThePodiumCard_WhenItsDotIsSelected()
    {
        // Arrange
        Register(MakeEntries(4), map: MapOf(("m", [1, 2, 3, 4])));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => MapDot(cut, 2));

        // Act
        MapDot(cut, 2).TriggerEvent("onfocus", EventArgs.Empty);

        // Assert
        cut.FindAll(".rankings-podium-card")[1].ClassList.ShouldContain("rankings-podium-card--hot");
    }

    [Fact]
    public void HighlightsTheDot_WhenThePointerIsOnItsRow()
    {
        // Arrange
        Register(MakeEntries(6), map: MapOf(("m", [1, 2, 3, 4, 5, 6])));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => MapDot(cut, 6));

        // Act
        Row(cut, 6).TriggerEvent("onmouseenter", EventArgs.Empty);

        // Assert
        MapDot(cut, 6).QuerySelector(".map-dot")!.ClassList.ShouldContain("map-dot--hot");
    }

    [Fact]
    public void ClearsTheHighlight_WhenThePointerLeavesTheRow()
    {
        // Arrange
        Register(MakeEntries(6), map: MapOf(("m", [1, 2, 3, 4, 5, 6])));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => MapDot(cut, 6));
        Row(cut, 6).TriggerEvent("onmouseenter", EventArgs.Empty);

        // Act
        Row(cut, 6).TriggerEvent("onmouseleave", EventArgs.Empty);

        // Assert
        MapDot(cut, 6).QuerySelector(".map-dot")!.ClassList.ShouldNotContain("map-dot--hot");
    }

    [Fact]
    public void SplitsTheListAfterRank10_SoThePhoneCanShowTheMapBetween()
    {
        // Arrange
        Register(MakeEntries(14), map: MapOf(("m", [1])));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> lists = cut.FindAll("ol.rankings-rows");
            lists.Count.ShouldBe(2);
            lists[0].QuerySelectorAll("li").Length.ShouldBe(7);
            lists[1].GetAttribute("start").ShouldBe("11");
        });
    }

    [Fact]
    public void OffersAGenderSwitchForThePhone_WhenGenderIsAll()
    {
        // Arrange
        Register(MakeEntries(5), map: MapOf(("f", [2, 4]), ("m", [1, 3, 5])));
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");
        cut.WaitForAssertion(() => cut.Find(".rankings-map-switch"));

        // Act
        cut.FindAll(".rankings-map-switch button").Single(b => b.TextContent.Trim() == "Karlar").Click();

        // Assert
        cut.Find(".rankings-map-switch button[aria-pressed='true']").TextContent.Trim().ShouldBe("Karlar");
        cut.FindAll(".rankings-map").Select(m => m.ClassList.Contains("rankings-map--off")).ShouldBe([true, false]);
    }

    [Fact]
    public void ShowsWomenOnThePhoneFirst_WhenGenderIsAll()
    {
        // Arrange
        Register(MakeEntries(5), map: MapOf(("f", [2, 4]), ("m", [1, 3, 5])));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".rankings-map").Select(m => m.ClassList.Contains("rankings-map--off")).ShouldBe([false, true]));
    }

    [Fact]
    public void OffersNoGenderSwitch_WhenOneGenderIsChosen()
    {
        // Arrange
        Register(MakeEntries(5), map: MapOf(("f", [1, 2])));

        // Act
        IRenderedComponent<RankingsIndex> cut = RenderAt("/rankings?gender=f");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".map-card"));
        cut.FindAll(".rankings-map-switch").ShouldBeEmpty();
        cut.Find(".rankings-map").ClassList.ShouldNotContain("rankings-map--off");
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static RankingEntry Entry(
        int rank,
        string name,
        string? club = "Breiðablik",
        int? birthYear = 2000,
        decimal result = 500m,
        decimal? bodyWeight = 80m,
        decimal? points = 90m,
        bool isClassic = true,
        string? photo = null) =>
        new(
            rank,
            name,
            $"athlete-{rank}",
            photo,
            club,
            birthYear,
            result,
            bodyWeight,
            points,
            isClassic,
            $"meet-{rank}",
            $"Mót {rank}",
            new DateOnly(2026, 3, 15));

    private static RankingMapResponse MapOf(params (string Gender, int[] Ranks)[] genders) => new(
        genders
            .Select(g => new RankingMapGender(
                g.Gender,
                g.Ranks.Select(r => new RankingMapDot(r, $"Keppandi {r} Jónsson", $"athlete-{r}", 500m - r, 80m + r, 200m - r)).ToList(),
                [new EqualPointsLine(100, [new EqualPointsLinePoint(70m, 600m), new EqualPointsLinePoint(100m, 700m)])]))
            .ToList(),
        2026);

    private static IElement MapDot(IRenderedComponent<RankingsIndex> cut, int rank) =>
        cut.Find($".map-svg--wide .map-pt[data-rank='{rank}']");

    private static IElement Row(IRenderedComponent<RankingsIndex> cut, int rank) =>
        cut.FindAll("li.rankings-row").Single(r => r.QuerySelector(".rankings-rank")!.TextContent.Trim() == rank.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static List<RankingEntry> MakeEntries(int count) =>
        Enumerable.Range(1, count).Select(i => Entry(i, $"Keppandi {i} Jónsson", points: 200m - i)).ToList();

    private static string PressedButton(IRenderedComponent<RankingsIndex> cut, string group) =>
        cut.Find($".switch-seg[aria-label='{group}'] button[aria-pressed='true']").TextContent.Trim();

    private static List<string> ButtonLabels(IRenderedComponent<RankingsIndex> cut, string group) =>
        cut.FindAll($".switch-seg[aria-label='{group}'] button").Select(b => b.TextContent.Trim()).ToList();

    private static IElement Button(IRenderedComponent<RankingsIndex> cut, string group, string label) =>
        cut.FindAll($".switch-seg[aria-label='{group}'] button").Single(b => b.TextContent.Trim() == label);

    private void AssertAddress(string expected)
    {
        BunitNavigationManager navigation = _context.Services.GetRequiredService<BunitNavigationManager>();
        navigation.Uri.ShouldBe($"http://localhost{expected}");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    private IRenderedComponent<RankingsIndex> RenderAt(string address)
    {
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(address);

        return _context.Render<RankingsIndex>();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(List<RankingEntry> entries, int? year = 2026, bool delay = false, bool fail = false, bool brokenRest = false, RankingMapResponse? map = null)
    {
        _handler = new RankingsMockHandler(entries, year, delay, fail, brokenRest, map ?? new RankingMapResponse([], year));
        HttpClient httpClient = new(_handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://images.example" })
            .Build());
        _context.AddAuthorization();
        _context.SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
    }

    private sealed class RankingsMockHandler(List<RankingEntry> entries, int? year, bool delay, bool fail, bool brokenRest, RankingMapResponse map) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public List<string> MapRequests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string query = request.RequestUri!.Query;

            if (request.RequestUri.AbsolutePath == "/rankings/map")
            {
                MapRequests.Add(query);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(map) };
            }

            Requests.Add(query);

            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (fail)
            {
                throw new HttpRequestException("Simulated network failure");
            }

            System.Collections.Specialized.NameValueCollection parameters = System.Web.HttpUtility.ParseQueryString(query);
            int page = int.Parse(parameters["page"] ?? "1", System.Globalization.CultureInfo.InvariantCulture);
            int pageSize = int.Parse(parameters["pageSize"] ?? "50", System.Globalization.CultureInfo.InvariantCulture);
            List<RankingEntry> items = entries.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            if (brokenRest && pageSize == 100)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new RankingsResponse(new PagedResponse<RankingEntry>(items, page, pageSize, entries.Count), year)),
            };
        }
    }
}
