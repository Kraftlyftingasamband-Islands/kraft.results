using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class AthletesIndexTests : IDisposable
{
    private static readonly ActiveAthleteWeightCategory F57 = new("57-f", "57", 57m);
    private static readonly ActiveAthleteWeightCategory F63 = new("63-f", "63", 63m);
    private static readonly ActiveAthleteWeightCategory M83 = new("83-m", "83", 83m);
    private static readonly ActiveAthleteWeightCategory M93 = new("93-m", "93", 93m);
    private static readonly ActiveAthleteWeightCategory M120Plus = new("120-plus-m", "120+", 999m);
    private static readonly IReadOnlyList<AthleteLetterCount> Letters = [new("A", 184), new("Á", 49), new("Þ", 64), new("Ö", 6)];

    private readonly BunitContext _context = new();
    private readonly List<string> _requests = [];

    private BunitNavigationManager Navigation => _context.Services.GetRequiredService<BunitNavigationManager>();

    [Fact]
    public void ShowsLoadingStateInitially()
    {
        // Arrange
        RegisterApi(Overview(), delay: true);

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.Find(".spinner").ShouldNotBeNull();
        cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki keppendur...");
    }

    [Fact]
    public void ShowsErrorWithRetryButton_WhenHttpRequestFails()
    {
        // Arrange
        RegisterFailingHttpClient();

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").ShouldNotBeNull();
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    [Fact]
    public void LoadsTheOverview()
    {
        // Arrange
        RegisterApi(Overview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() => _requests.ShouldBe(["/athletes/overview"]));
    }

    [Fact]
    public void ShowsSearchField_WithPlaceholder()
    {
        // Arrange
        RegisterApi(Overview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.Find("input[type='search']").GetAttribute("placeholder").ShouldBe("Finna keppanda, virkan eða fyrrverandi");
    }

    [Fact]
    public void DoesNotFocusTheSearchField()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();
        cut.WaitForAssertion(() => cut.FindAll(".athlete-row").Count.ShouldBe(1));

        // Assert
        _context.JSInterop.VerifyNotInvoke("Blazor._internal.domWrapper.focus");
        cut.Find("input[type='search']").HasAttribute("autofocus").ShouldBeFalse();
    }

    [Fact]
    public void ShowsHeadingWithCountAndActiveYears()
    {
        // Arrange
        RegisterApi(Overview(Active("a", "Anna"), Active("b", "Bjarki")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Virkir keppendur (2)");
            cut.Find(".athletes-heading small").TextContent.ShouldBe("kepptu 2025 eða 2026");
        });
    }

    [Fact]
    public void RowLinksNameToTheAthletePage()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement link = cut.Find(".athlete-row a.athlete-name");
            link.TextContent.ShouldBe("Jón Jónsson");
            link.GetAttribute("href").ShouldBe("/athletes/jon-jonsson");
        });
    }

    [Fact]
    public void RowShowsBirthYearClubWeightClassesAndMeetCount()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson", 1990, "Ármann", [M93, M83], 12)));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athlete-born").TextContent.ShouldBe("f. 1990");
            cut.Find(".athlete-club").TextContent.ShouldBe("Ármann");
            cut.FindAll(".athlete-class").Select(x => x.TextContent).ShouldBe(["93", "83"]);
            cut.Find(".athlete-meets").TextContent.ShouldBe("12 mót");
        });
    }

    [Fact]
    public void RowOmitsBirthYearClubAndWeightClasses_WhenUnknown()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson", null, null, [], 1)));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athlete-meets").TextContent.ShouldBe("1 mót");
            cut.FindAll(".athlete-born").ShouldBeEmpty();
            cut.FindAll(".athlete-club").ShouldBeEmpty();
            cut.FindAll(".athlete-classes").ShouldBeEmpty();
        });
    }

    [Fact]
    public void RowHasNoPhoto()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athlete-row").ShouldNotBeNull();
            cut.FindAll(".athlete-row img").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsEachLetterOnItsFirstRowOnly_TellingAccentedLettersApart()
    {
        // Arrange
        RegisterApi(Overview(
            Active("a1", "Anna"),
            Active("a2", "Ari"),
            Active("a3", "Ásta"),
            Active("a4", "Örn")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".athlete-row .athlete-initial").Select(x => x.TextContent).ShouldBe(["A", string.Empty, "Á", "Ö"]));
    }

    [Fact]
    public void ShowsActiveAthletesInTheOrderTheApiReturns()
    {
        // Arrange
        RegisterApi(Overview(Active("z", "Zeta"), Active("th", "Þór"), Active("o", "Örn")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".athlete-name").Select(x => x.TextContent).ShouldBe(["Zeta", "Þór", "Örn"]));
    }

    [Fact]
    public void KeepsServerRenderedOverview_WithoutSpinnerOrSecondFetch()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson")));
        BunitPersistentComponentState state = _context.AddPersistentState();
        IRenderedComponent<AthletesIndex> prerendered = _context.Render<AthletesIndex>();
        prerendered.WaitForAssertion(() => prerendered.FindAll(".athlete-row").Count.ShouldBe(1));
        state.TriggerOnPersisting();
        _requests.Clear();

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.FindAll(".spinner").ShouldBeEmpty();
        cut.FindAll(".athlete-row").Count.ShouldBe(1);
        _requests.ShouldBeEmpty();
    }

    [Fact]
    public void TypingTwoCharacters_PutsTheSearchInTheAddress_ReplacingTheHistoryEntry()
    {
        // Arrange
        RegisterApi(Overview());
        Navigation.NavigateTo("/athletes");
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Act
        cut.Find("input[type='search']").Input(" jo ");

        // Assert
        cut.WaitForAssertion(() => Navigation.Uri.ShouldBe("http://localhost/athletes?search=jo"));
        Navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    [Fact]
    public async Task TypingOneCharacter_DoesNotSearch()
    {
        // Arrange
        RegisterApi(Overview());
        Navigation.NavigateTo("/athletes");
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();
        int entries = Navigation.History.Count;

        // Act
        await cut.Find("input[type='search']").InputAsync(new ChangeEventArgs { Value = "j" });

        // Assert
        await Task.Delay(400, Xunit.TestContext.Current.CancellationToken);
        Navigation.History.Count.ShouldBe(entries);
        _requests.ShouldNotContain(x => x.Contains("search=", StringComparison.Ordinal));
    }

    [Fact]
    public void ClearingTheField_DropsTheSearchFromTheAddress()
    {
        // Arrange
        RegisterApi(Overview());
        IRenderedComponent<AthletesIndex> cut = RenderAt("jon");

        // Act
        cut.Find("input[type='search']").Input(string.Empty);

        // Assert
        cut.WaitForAssertion(() => Navigation.Uri.ShouldBe("http://localhost/athletes"));
        Navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    [Fact]
    public void RestoresTheSearchFromTheAddress()
    {
        // Arrange
        RegisterApi(Overview(), [Summary("jon-jonsson", "Jón Jónsson")]);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAt("jón");

        // Assert
        cut.Find("input[type='search']").GetAttribute("value").ShouldBe("jón");
        cut.WaitForAssertion(() =>
            _requests.ShouldContain("/athletes?search=j%C3%B3n"));
    }

    [Fact]
    public void Search_ReplacesTheList_WithActiveThenOtherMatches()
    {
        // Arrange
        RegisterApi(
            Overview(Active("jon-jonsson", "Jón Jónsson", 1990, "Ármann", [M93], 12), Active("anna", "Anna")),
            [Summary("jon-eldri", "Jón Eldri", 1950, "Gamla félagið", 3), Summary("jon-jonsson", "Jón Jónsson", 1990, "Ármann", 12)]);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAt("jon");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".athletes-heading").ShouldBeEmpty();
            cut.FindAll("h2").Select(x => x.TextContent).ShouldBe(["Virkir (1)", "Aðrir (1)"]);
            IReadOnlyList<AngleSharp.Dom.IElement> lists = cut.FindAll("ul.athlete-list");
            lists[0].QuerySelector(".athlete-name")!.TextContent.ShouldBe("Jón Jónsson");
            lists[0].QuerySelectorAll(".athlete-class").Select(x => x.TextContent).ShouldBe(["93"]);
            lists[1].QuerySelector(".athlete-name")!.TextContent.ShouldBe("Jón Eldri");
            lists[1].QuerySelector(".athlete-born")!.TextContent.ShouldBe("f. 1950");
            lists[1].QuerySelector(".athlete-club")!.TextContent.ShouldBe("Gamla félagið");
            lists[1].QuerySelector(".athlete-meets")!.TextContent.ShouldBe("3 mót");
            lists[1].QuerySelectorAll(".athlete-classes").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Search_ShowsNoLetters()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson")), [Summary("jon-jonsson", "Jón Jónsson")]);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAt("jon");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athlete-row").ShouldNotBeNull();
            cut.FindAll(".athlete-initial").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Search_HidesTheActiveGroup_WhenNoActiveAthleteMatches()
    {
        // Arrange
        RegisterApi(Overview(Active("anna", "Anna")), [Summary("jon-eldri", "Jón Eldri")]);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAt("jon");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2").Select(x => x.TextContent).ShouldBe(["Aðrir (1)"]));
    }

    [Fact]
    public void Search_HidesTheOtherGroup_WhenOnlyActiveAthletesMatch()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson")), [Summary("jon-jonsson", "Jón Jónsson")]);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAt("jon");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("h2").Select(x => x.TextContent).ShouldBe(["Virkir (1)"]));
    }

    [Fact]
    public void Search_SaysSo_WhenNothingMatches()
    {
        // Arrange
        RegisterApi(Overview(Active("anna", "Anna")), []);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAt("zzz");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athlete-search-empty").TextContent.ShouldBe("Enginn keppandi passar við „zzz“.");
            cut.FindAll("ul.athlete-list").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsAClassChartPerGender_WithEachRecentClassOrderedByWeight()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<AngleSharp.Dom.IElement> charts = cut.FindAll(".athlete-class-chart");
            charts.Select(c => c.QuerySelector(".athlete-gender-button")!.TextContent.Trim()).ShouldBe(["Konur 2", "Karlar 4"]);
            charts[0].QuerySelectorAll(".athlete-class-title").Select(x => x.TextContent).ShouldBe(["57", "63"]);
            charts[1].QuerySelectorAll(".athlete-class-title").Select(x => x.TextContent).ShouldBe(["83", "93", "120+"]);
        });
    }

    [Fact]
    public void ClassChart_CountsAnAthleteInEachOfTheirRecentClasses()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<AngleSharp.Dom.IElement> charts = cut.FindAll(".athlete-class-chart");
            charts[0].QuerySelectorAll(".athlete-class-count").Select(x => x.TextContent).ShouldBe(["1", "2"]);
            charts[1].QuerySelectorAll(".athlete-class-count").Select(x => x.TextContent).ShouldBe(["2", "2", "1"]);
        });
    }

    [Fact]
    public void ClassCharts_ShareOneScale()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".athlete-class-bar").Select(x => x.GetAttribute("style")).ShouldBe(
                ["height: 36%", "height: 72%", "height: 72%", "height: 72%", "height: 36%"]));
    }

    [Fact]
    public void ClassButtons_SayGenderClassAndCount()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".athlete-class-button")[0].GetAttribute("aria-label").ShouldBe("Konur 57 kg, 1 keppandi"));
    }

    [Fact]
    public void NothingIsPressed_WithoutFilters()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".athlete-class-chart button").Select(x => x.GetAttribute("aria-pressed")).ShouldAllBe(x => x == "false");
            cut.FindAll(".athlete-class-chart button").Select(x => x.GetAttribute("type")).ShouldAllBe(x => x == "button");
            cut.FindAll(".athletes-clear-filters").ShouldBeEmpty();
        });
    }

    [Fact]
    public void PressingAGender_PutsItInTheAddress_AddingAHistoryEntry()
    {
        // Arrange
        RegisterApi(FilterOverview());
        Navigation.NavigateTo("/athletes");
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();
        cut.WaitForAssertion(() => cut.FindAll(".athlete-gender-button").Count.ShouldBe(2));

        // Act
        cut.FindAll(".athlete-gender-button")[0].Click();

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes?gender=f");
        Navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeFalse();
    }

    [Fact]
    public void GenderFilter_ListsThatGender_AndPressesItsButton()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "f" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Konur (2)");
            cut.FindAll(".athlete-name").Select(x => x.TextContent).ShouldBe(["Anna", "Birta"]);
            cut.FindAll(".athlete-gender-button").Select(x => x.GetAttribute("aria-pressed")).ShouldBe(["true", "false"]);
        });
    }

    [Fact]
    public void PressingAClass_PutsGenderAndClassInTheAddress()
    {
        // Arrange
        RegisterApi(FilterOverview());
        Navigation.NavigateTo("/athletes");
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();
        cut.WaitForAssertion(() => cut.FindAll(".athlete-class-button").Count.ShouldBe(5));

        // Act
        cut.FindAll(".athlete-class-button")[3].Click();

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes?gender=m&class=93-m");
        Navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeFalse();
    }

    [Fact]
    public void ClassFilter_ListsEveryoneWithThatRecentClass_EvenWithAnotherClass()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "m", ["class"] = "83-m" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Karlar í 83 kg flokki (2)");
            cut.FindAll(".athlete-name").Select(x => x.TextContent).ShouldBe(["Ari", "Egill"]);
        });
    }

    [Fact]
    public void ClassFilter_PressesTheClassButNotTheGender()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "m", ["class"] = "93-m" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".athlete-gender-button").Select(x => x.GetAttribute("aria-pressed")).ShouldBe(["false", "false"]);
            cut.FindAll(".athlete-class-button").Select(x => x.GetAttribute("aria-pressed")).ShouldBe(["false", "false", "false", "true", "false"]);
        });
    }

    [Fact]
    public void ClassFilter_HighlightsTheFilteredClassOnEachRow()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "m", ["class"] = "93-m" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement row = cut.FindAll(".athlete-row")[0];
            row.QuerySelector(".athlete-name")!.TextContent.ShouldBe("Ari");
            row.QuerySelectorAll(".athlete-class").Select(x => x.ClassList.Contains("athlete-class-filtered")).ShouldBe([true, false]);
        });
    }

    [Fact]
    public void PressingThePressedClass_ClearsIt()
    {
        // Arrange
        RegisterApi(FilterOverview());
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "m", ["class"] = "93-m" });
        cut.WaitForAssertion(() => cut.FindAll(".athlete-class-button").Count.ShouldBe(5));

        // Act
        cut.FindAll(".athlete-class-button")[3].Click();

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes");
        Navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeFalse();
    }

    [Fact]
    public void PressingThePressedGender_ClearsIt()
    {
        // Arrange
        RegisterApi(FilterOverview());
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "f" });
        cut.WaitForAssertion(() => cut.FindAll(".athlete-gender-button").Count.ShouldBe(2));

        // Act
        cut.FindAll(".athlete-gender-button")[0].Click();

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes");
    }

    [Fact]
    public void PressingAGender_WhileItsClassIsChosen_KeepsTheGenderAndDropsTheClass()
    {
        // Arrange
        RegisterApi(FilterOverview());
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "m", ["class"] = "93-m" });
        cut.WaitForAssertion(() => cut.FindAll(".athlete-gender-button").Count.ShouldBe(2));

        // Act
        cut.FindAll(".athlete-gender-button")[1].Click();

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes?gender=m");
    }

    [Fact]
    public void ChoosingAFilter_KeepsTheOtherFilters()
    {
        // Arrange
        RegisterApi(FilterOverview());
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["club"] = "armann" });
        cut.WaitForAssertion(() => cut.FindAll(".athlete-gender-button").Count.ShouldBe(2));

        // Act
        cut.FindAll(".athlete-gender-button")[1].Click();

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes?club=armann&gender=m");
    }

    [Fact]
    public void AClassWithoutAGender_TakesTheGenderOfTheClass()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["class"] = "63-f" });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athletes-heading h2").TextContent.ShouldBe("Konur í 63 kg flokki (2)"));
    }

    [Fact]
    public void IgnoresAClassOfTheOtherGender()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "f", ["class"] = "93-m" });

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athletes-heading h2").TextContent.ShouldBe("Konur (2)"));
    }

    [Fact]
    public void IgnoresUnknownFilterValues()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "x", ["class"] = "999-m", ["club"] = "nowhere" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Virkir keppendur (6)");
            cut.FindAll(".athletes-clear-filters").ShouldBeEmpty();
            cut.Find("select.athletes-club").GetAttribute("value").ShouldBeNullOrEmpty();
        });
    }

    [Fact]
    public void ClubDropdown_ListsClubsOfActiveAthletesByName()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<AngleSharp.Dom.IElement> options = cut.FindAll("select.athletes-club option");
            options.Select(x => x.TextContent).ShouldBe(["Öll félög", "Akranes", "Ármann", "Breiðablik"]);
            options.Select(x => x.GetAttribute("value")).ShouldBe([string.Empty, "akranes", "armann", "breidablik"]);
        });
    }

    [Fact]
    public void ChoosingAClub_PutsItInTheAddress_AddingAHistoryEntry()
    {
        // Arrange
        RegisterApi(FilterOverview());
        Navigation.NavigateTo("/athletes");
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();
        cut.WaitForAssertion(() => cut.Find("select.athletes-club"));

        // Act
        cut.Find("select.athletes-club").Change("breidablik");

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes?club=breidablik");
        Navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeFalse();
    }

    [Fact]
    public void ClubFilter_ListsThatClub_AndCountsTheChartsForIt()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["club"] = "breidablik" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Virkir keppendur (2)");
            cut.FindAll(".athlete-name").Select(x => x.TextContent).ShouldBe(["Birta", "Bjarki"]);
            cut.FindAll(".athlete-gender-button").Select(x => x.TextContent.Trim()).ShouldBe(["Konur 1", "Karlar 1"]);
            cut.FindAll(".athlete-class-count").Select(x => x.TextContent).ShouldBe(["1", "1", "0", "1", "0"]);
        });
    }

    [Fact]
    public void ClubFilter_DisablesClassesWithoutAthletes_KeepingThemVisible()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["club"] = "breidablik" });

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".athlete-class-button").Select(x => x.HasAttribute("disabled")).ShouldBe([false, false, true, false, true]));
    }

    [Fact]
    public void ClubFilter_KeepsThePressedClassEnabled_WhenItHasNoAthletes()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["club"] = "breidablik", ["class"] = "83-m" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement pressed = cut.Find(".athlete-class-button[aria-pressed='true']");
            pressed.QuerySelector(".athlete-class-title")!.TextContent.ShouldBe("83");
            pressed.HasAttribute("disabled").ShouldBeFalse();
        });
    }

    [Fact]
    public void ClassGenderAndClubCombine()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "m", ["class"] = "93-m", ["club"] = "armann" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Karlar í 93 kg flokki (1)");
            cut.FindAll(".athlete-name").Select(x => x.TextContent).ShouldBe(["Ari"]);
            cut.Find("select.athletes-club").GetAttribute("value").ShouldBe("armann");
        });
    }

    [Fact]
    public void ClearingFilters_DropsGenderClassAndClub_AddingAHistoryEntry()
    {
        // Arrange
        RegisterApi(FilterOverview());
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "m", ["class"] = "93-m", ["club"] = "armann" });
        cut.WaitForAssertion(() => cut.Find(".athletes-clear-filters").TextContent.ShouldBe("Hreinsa síur"));

        // Act
        cut.Find(".athletes-clear-filters").Click();

        // Assert
        Navigation.Uri.ShouldBe("http://localhost/athletes");
        Navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeFalse();
    }

    [Fact]
    public void SaysSo_WhenNoActiveAthleteMatchesTheFilters()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["club"] = "akranes", ["gender"] = "f" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Konur (0)");
            cut.Find(".athletes-filter-empty").TextContent.ShouldBe("Enginn virkur keppandi passar við síurnar.");
            cut.FindAll("ul.athlete-list").ShouldBeEmpty();
        });
    }

    [Fact]
    public void FollowsTheAddress_WhenGoingBack()
    {
        // Arrange
        RegisterApi(FilterOverview());
        Navigation.NavigateTo("/athletes");
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();
        cut.WaitForAssertion(() => cut.FindAll(".athlete-gender-button").Count.ShouldBe(2));
        cut.FindAll(".athlete-gender-button")[0].Click();
        cut.WaitForAssertion(() => cut.Find(".athletes-heading h2").TextContent.ShouldBe("Konur (2)"));

        // Act
        Navigation.NavigateTo("/athletes");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athletes-heading h2").TextContent.ShouldBe("Virkir keppendur (6)"));
    }

    [Fact]
    public void Search_HidesChartsAndClubDropdown_AndIgnoresTheFilters()
    {
        // Arrange
        RegisterApi(FilterOverview(), [Summary("anna", "Anna"), Summary("ari", "Ari")]);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["search"] = "an", ["gender"] = "m", ["club"] = "armann" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("h2").Select(x => x.TextContent).ShouldBe(["Virkir (2)"]);
            cut.FindAll(".athlete-class-chart").ShouldBeEmpty();
            cut.FindAll("select.athletes-club").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ClearingTheSearch_RestoresChartsDropdownAndFilters()
    {
        // Arrange
        RegisterApi(FilterOverview(), [Summary("anna", "Anna")]);
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["search"] = "an", ["gender"] = "f" });

        // Act
        cut.Find("input[type='search']").Input(string.Empty);

        // Assert
        cut.WaitForAssertion(() =>
        {
            Navigation.Uri.ShouldBe("http://localhost/athletes?gender=f");
            cut.FindAll(".athlete-class-chart").Count.ShouldBe(2);
            cut.FindAll("select.athletes-club").Count.ShouldBe(1);
            cut.Find(".athletes-heading h2").TextContent.ShouldBe("Konur (2)");
        });
    }

    [Fact]
    public void ShowsAllAthletesHeading_WithTheRegisterTotal_UnderTheList()
    {
        // Arrange
        RegisterApi(Overview(Active("a", "Anna")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement section = cut.Find("#allir-keppendur");
            section.QuerySelector("h2")!.TextContent.ShouldBe("Allir keppendur (2.114)");
            section.QuerySelector("small")!.TextContent.ShouldBe("frá upphafi, eftir upphafsstaf");
            cut.FindAll("ul.athlete-list, #allir-keppendur").Select(x => x.TagName).ShouldBe(["UL", "SECTION"]);
        });
    }

    [Fact]
    public void AllAthletesHeading_IsNotAListHeading()
    {
        // Arrange
        RegisterApi(Overview(Active("a", "Anna")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#allir-keppendur h2").ShouldNotBeNull();
            cut.FindAll(".athletes-heading h2").Select(x => x.TextContent).ShouldBe(["Virkir keppendur (1)"]);
        });
    }

    [Fact]
    public void ShowsALetterBoard_WithOneSquarePerLetter_LinkingToItsPage()
    {
        // Arrange
        RegisterApi(Overview(Active("a", "Anna")));

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("#allir-keppendur .athlete-board-square").Select(x => x.GetAttribute("href"))
                .ShouldBe(["/athletes/letter/A", "/athletes/letter/%C3%81", "/athletes/letter/%C3%9E", "/athletes/letter/%C3%96"]);
            cut.FindAll("#allir-keppendur [aria-current]").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsTheBoard_WhenNoActiveAthleteMatchesTheFilters()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["club"] = "akranes", ["gender"] = "f" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-filter-empty").ShouldNotBeNull();
            cut.FindAll("#allir-keppendur .athlete-board-square").Count.ShouldBe(Letters.Count);
        });
    }

    [Fact]
    public void ListHeading_LinksToTheBoard_WithoutFilters()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = _context.Render<AthletesIndex>();

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement link = cut.Find(".athletes-heading .athletes-all-link");
            link.TextContent.ShouldBe("Allir keppendur");
            link.GetAttribute("href").ShouldBe("/athletes#allir-keppendur");
            cut.FindAll(".athletes-clear-filters").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ClearFilters_TakesThePlaceOfTheBoardLink_WhileFiltered()
    {
        // Arrange
        RegisterApi(FilterOverview());

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAtQuery(new() { ["gender"] = "f" });

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-heading .athletes-clear-filters").TextContent.ShouldBe("Hreinsa síur");
            cut.FindAll(".athletes-all-link").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Search_HidesTheBoard()
    {
        // Arrange
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson")), [Summary("jon-jonsson", "Jón Jónsson")]);

        // Act
        IRenderedComponent<AthletesIndex> cut = RenderAt("jon");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athlete-row").ShouldNotBeNull();
            cut.FindAll("#allir-keppendur").ShouldBeEmpty();
            cut.FindAll(".athlete-board").ShouldBeEmpty();
        });
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static AthletesOverview Overview(params ActiveAthlete[] athletes) => new(2025, athletes, 2114, Letters);

    private static ActiveAthlete Active(string slug, string name, int? yearOfBirth = 1990, string? club = null, IReadOnlyList<ActiveAthleteWeightCategory>? weightCategories = null, int participationCount = 1) =>
        new(slug, name, yearOfBirth, "m", club, club is null ? null : "club", participationCount, weightCategories ?? [M83]);

    private static ActiveAthlete Man(string slug, string name, string? clubSlug, params ActiveAthleteWeightCategory[] weightCategories) =>
        new(slug, name, 1990, "m", ClubTitle(clubSlug), clubSlug, 1, weightCategories);

    private static ActiveAthlete Woman(string slug, string name, string? clubSlug, params ActiveAthleteWeightCategory[] weightCategories) =>
        new(slug, name, 1990, "f", ClubTitle(clubSlug), clubSlug, 1, weightCategories);

    private static string? ClubTitle(string? clubSlug) => clubSlug switch
    {
        null => null,
        "armann" => "Ármann",
        "breidablik" => "Breiðablik",
        "akranes" => "Akranes",
        _ => clubSlug,
    };

    private static AthleteSummary Summary(string slug, string name, int? yearOfBirth = 1990, string? club = null, int participationCount = 1) =>
        new(slug, name, yearOfBirth, "m", ["open"], participationCount, club, false);

    // Anna and Birta are women; Ari has two recent classes; Egill has no club.
    private static AthletesOverview FilterOverview() => Overview(
        Woman("anna", "Anna", "armann", F63),
        Woman("birta", "Birta", "breidablik", F57, F63),
        Man("ari", "Ari", "armann", M93, M83),
        Man("bjarki", "Bjarki", "breidablik", M93),
        Man("dadi", "Daði", "akranes", M120Plus),
        Man("egill", "Egill", null, M83));

    private IRenderedComponent<AthletesIndex> RenderAtQuery(Dictionary<string, object?> query)
    {
        Navigation.NavigateTo(Navigation.GetUriWithQueryParameters("/athletes", query));
        return _context.Render<AthletesIndex>();
    }

    private IRenderedComponent<AthletesIndex> RenderAt(string search)
    {
        Navigation.NavigateTo(Navigation.GetUriWithQueryParameters("/athletes", new Dictionary<string, object?> { ["search"] = search }));
        return _context.Render<AthletesIndex>();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterApi(AthletesOverview overview, List<AthleteSummary>? searchResults = null, bool delay = false)
    {
        AthletesApiHandler handler = new(overview, searchResults ?? [], delay, _requests);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterFailingHttpClient()
    {
        FailingHttpMessageHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class AthletesApiHandler(AthletesOverview overview, List<AthleteSummary> searchResults, bool delay, List<string> requests) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (requests)
            {
                requests.Add(request.RequestUri!.PathAndQuery);
            }

            if (delay)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            JsonContent content = request.RequestUri.AbsolutePath == "/athletes/overview"
                ? JsonContent.Create(overview)
                : JsonContent.Create(searchResults);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }
    }
}
