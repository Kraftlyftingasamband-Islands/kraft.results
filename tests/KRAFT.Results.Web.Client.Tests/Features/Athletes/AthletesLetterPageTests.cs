using System.Net;
using System.Net.Http.Json;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes;

public sealed class AthletesLetterPageTests : IDisposable
{
    private static readonly IReadOnlyList<AthleteLetterCount> Letters = [new("A", 2), new("Á", 1), new("Þ", 3), new("Ö", 1)];

    private readonly BunitContext _context = new();
    private readonly List<string> _requests = [];

    [Fact]
    public void LoadsTheOverviewAndTheAthletesUnderTheLetter()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });

        // Act
        Render("Þ");

        // Assert
        Eventually.Assert(() => _requests.Order(StringComparer.Ordinal).ShouldBe(["/athletes/overview", "/athletes?letter=%C3%9E"]));
    }

    [Fact]
    public void HeadingNamesTheLetter()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() => cut.Find("h1 > button").TextContent.Trim().ShouldBe("Keppendur á Þ"));
    }

    [Fact]
    public void LowerCaseLetter_ShowsAndLoadsItsUpperCaseForm()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("þ");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1 > button").TextContent.Trim().ShouldBe("Keppendur á Þ");
            cut.FindAll(".athlete-row").Count.ShouldBe(1);
            _requests.ShouldContain("/athletes?letter=%C3%9E");
        });
    }

    [Fact]
    public void SetsBrowserTabTitle_WithTheLetterInUpperCase()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = _context.Render<AthletesLetterPage>(
            p => p.Add(c => c.Letter, "þ"));

        // Assert
        cut.WaitForAssertion(() =>
        {
            RenderFragment title = cut.FindComponent<PageTitle>().Instance.ChildContent!;
            WebUtility.HtmlDecode(_context.Render(title).Markup).ShouldBe("Keppendur á Þ");
        });
    }

    [Fact]
    public void ArrowsStepToTheNeighbouringLettersOnceLoaded()
    {
        // Arrange
        RegisterApi(new() { ["Á"] = [Summary("asta", "Ásta")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Á");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("a[aria-label='Fyrri stafur']").GetAttribute("href").ShouldBe("/athletes/letter/A");
            cut.Find("a[aria-label='Næsti stafur']").GetAttribute("href").ShouldBe("/athletes/letter/%C3%9E");
        });
    }

    [Fact]
    public void ShowsTheCountOfAthletesAndActiveAthletes()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór", isActive: true), Summary("thora", "Þóra"), Summary("thorir", "Þórir")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athletes-letter-heading small").TextContent.ShouldBe("3 keppendur, þar af 1 virkur"));
    }

    [Fact]
    public void CountLine_UsesTheSingular_ForOneAthlete()
    {
        // Arrange
        RegisterApi(new() { ["Ö"] = [Summary("orn", "Örn")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Ö");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athletes-letter-heading small").TextContent.ShouldBe("1 keppandi, þar af 0 virkir"));
    }

    [Fact]
    public void LinksBackToTheActiveAthletes()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement link = cut.Find(".athletes-letter-back");
            link.TextContent.ShouldBe("Virkir keppendur");
            link.GetAttribute("href").ShouldBe("/athletes");
        });
    }

    [Fact]
    public void RowShowsNameBirthYearClubAndMeetCount()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór", yearOfBirth: 1969, club: "Denmark", participationCount: 7)] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement row = cut.Find(".athlete-row");
            row.QuerySelector("a.athlete-name")!.GetAttribute("href").ShouldBe("/athletes/thor");
            row.QuerySelector(".athlete-name")!.TextContent.ShouldBe("Þór");
            row.QuerySelector(".athlete-born")!.TextContent.ShouldBe("f. 1969");
            row.QuerySelector(".athlete-club")!.TextContent.ShouldBe("Denmark");
            row.QuerySelector(".athlete-meets")!.TextContent.ShouldBe("7 mót");
        });
    }

    [Fact]
    public void RowLeavesOutUnknownBirthYearAndClub()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór", yearOfBirth: null, club: null)] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement row = cut.Find(".athlete-row");
            row.QuerySelector(".athlete-born").ShouldBeNull();
            row.QuerySelector(".athlete-club").ShouldBeNull();
        });
    }

    [Theory]
    [InlineData("f", "Virk")]
    [InlineData("m", "Virkur")]
    public void ActiveRow_IsMarkedByGender(string gender, string label)
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór", gender: gender, isActive: true)] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".athlete-row .athlete-active").TextContent.ShouldBe(label));
    }

    [Fact]
    public void InactiveRow_IsNotMarked()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".athlete-row").Count.ShouldBe(1);
            cut.FindAll(".athlete-active").ShouldBeEmpty();
        });
    }

    [Fact]
    public void BoardStartsClosed_WhenTheLetterHasAthletes()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".athlete-row").Count.ShouldBe(1);
            cut.FindAll(".athlete-board").ShouldBeEmpty();
            cut.Find("h1 > button").GetAttribute("aria-expanded").ShouldBe("false");
        });
    }

    [Fact]
    public void PressingTheHeading_ShowsTheBoardWithTheCurrentLetterMarked()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");
        cut.WaitForAssertion(() => cut.FindAll(".athlete-row").Count.ShouldBe(1));

        // Act
        cut.Find("h1 > button").Click();

        // Assert
        cut.Find("h1 > button").GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find(".athlete-board [aria-current='page']").GetAttribute("href").ShouldBe("/athletes/letter/%C3%9E");
    }

    [Fact]
    public void PressingTheHeadingAgain_HidesTheBoard()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");
        cut.WaitForAssertion(() => cut.FindAll(".athlete-row").Count.ShouldBe(1));
        cut.Find("h1 > button").Click();

        // Act
        cut.Find("h1 > button").Click();

        // Assert
        cut.FindAll(".athlete-board").ShouldBeEmpty();
    }

    [Fact]
    public void LetterWithoutAthletes_ShowsEmptyStateAndOpensTheBoard()
    {
        // Arrange
        RegisterApi([]);

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Q");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".athletes-letter-empty").TextContent.ShouldBe("Enginn keppandi á Q.");
            cut.FindAll(".athlete-row").ShouldBeEmpty();
            cut.FindAll(".athlete-board-square").Count.ShouldBe(Letters.Count);
            cut.Find("h1 > button").GetAttribute("aria-expanded").ShouldBe("true");
        });
    }

    [Fact]
    public void MovingToAnotherLetter_NeverShowsKeptDataOfTheFirst()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")], ["Ö"] = [Summary("orn", "Örn")] });
        BunitPersistentComponentState state = _context.AddPersistentState();
        IRenderedComponent<AthletesLetterPage> prerendered = Render("Þ");
        prerendered.WaitForAssertion(() => prerendered.Find("a[href='/athletes/thor']"));
        state.TriggerOnPersisting();

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Ö");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("a.athlete-name").Select(x => x.GetAttribute("href")).ShouldBe(["/athletes/orn"]);
            cut.Markup.ShouldNotContain("/athletes/thor");
        });
    }

    [Fact]
    public void ShowsServerRenderedData_WithoutFetchingAgain()
    {
        // Arrange
        RegisterApi(new() { ["Þ"] = [Summary("thor", "Þór")] });
        BunitPersistentComponentState state = _context.AddPersistentState();
        IRenderedComponent<AthletesLetterPage> prerendered = Render("Þ");
        prerendered.WaitForAssertion(() => prerendered.Find("a[href='/athletes/thor']"));
        state.TriggerOnPersisting();
        _requests.Clear();

        // Act
        IRenderedComponent<AthletesLetterPage> cut = Render("Þ");

        // Assert
        cut.Find("a[href='/athletes/thor']").ShouldNotBeNull();
        _requests.ShouldBeEmpty();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static AthleteSummary Summary(string slug, string name, int? yearOfBirth = 1990, string? club = null, int participationCount = 1, string gender = "m", bool isActive = false) =>
        new(slug, name, yearOfBirth, gender, ["open"], participationCount, club, isActive);

    private IRenderedComponent<AthletesLetterPage> Render(string letter) =>
        _context.Render<AthletesLetterPage>(p => p.Add(c => c.Letter, letter));

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterApi(Dictionary<string, List<AthleteSummary>> athletesByLetter)
    {
        AthletesOverview overview = new(2025, [], athletesByLetter.Values.Sum(x => x.Count), Letters);
        LetterApiHandler handler = new(overview, athletesByLetter, _requests);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class LetterApiHandler(AthletesOverview overview, Dictionary<string, List<AthleteSummary>> athletesByLetter, List<string> requests) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (requests)
            {
                requests.Add(request.RequestUri!.PathAndQuery);
            }

            JsonContent content;
            if (request.RequestUri.AbsolutePath == "/athletes/overview")
            {
                content = JsonContent.Create(overview);
            }
            else
            {
                string letter = Uri.UnescapeDataString(request.RequestUri.Query["?letter=".Length..]);
                content = JsonContent.Create(athletesByLetter.GetValueOrDefault(letter, []));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
