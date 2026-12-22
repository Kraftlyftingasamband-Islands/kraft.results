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
        RegisterApi(Overview(Active("jon-jonsson", "Jón Jónsson", 1990, "Ármann", ["93", "83"], 12)));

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
            Overview(Active("jon-jonsson", "Jón Jónsson", 1990, "Ármann", ["93"], 12), Active("anna", "Anna")),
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

    public void Dispose()
    {
        _context.Dispose();
    }

    private static AthletesOverview Overview(params ActiveAthlete[] athletes) => new(2025, athletes);

    private static ActiveAthlete Active(string slug, string name, int? yearOfBirth = 1990, string? club = null, IReadOnlyList<string>? weightCategories = null, int participationCount = 1) =>
        new(slug, name, yearOfBirth, "m", club, club is null ? null : "club", participationCount, weightCategories ?? ["83"]);

    private static AthleteSummary Summary(string slug, string name, int? yearOfBirth = 1990, string? club = null, int participationCount = 1) =>
        new(slug, name, yearOfBirth, "m", ["open"], participationCount, club);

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
