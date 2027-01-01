using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using KRAFT.Results.Contracts.Eras;
using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records.Board;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Records.Board;

public sealed class RecordBoardPageTests : IDisposable
{
    private static readonly EraSummary OlderEra = new(1, "Fyrir ÍSÍ", "fyrir-isi", new DateOnly(2000, 1, 1), new DateOnly(2009, 12, 31), false, true, false);
    private static readonly EraSummary CurrentEra = new(2, "ÍSÍ", "isi", new DateOnly(2011, 1, 1), new DateOnly(2099, 12, 31), true, true, true);
    private static readonly EraSummary LaterEra = new(3, "Næsta", "naesta", new DateOnly(2030, 1, 1), new DateOnly(2099, 12, 31), false, true, false);

    private readonly BunitContext _context = new();
    private BoardMockHandler? _handler;

    [Fact]
    public void ShowsLoadingSpinner_WhileRecordsAreFetched()
    {
        // Arrange
        Register(delayRecords: true);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".visually-hidden").TextContent.ShouldBe("Sæki met..."));
    }

    [Fact]
    public void ShowsErrorWithRetry_WhenRecordsFetchFails()
    {
        // Arrange
        Register(failRecords: true);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".retry-btn").ShouldNotBeNull());
    }

    [Fact]
    public void ShowsEraLoadError_AndStillLoadsTheBoard_WhenErasFailToLoad()
    {
        // Arrange
        Register(failEras: true);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".era-load-error").TextContent.ShouldBe("Ekki tókst að sækja tímabilsgögn.");
            cut.Find(".board-table").ShouldNotBeNull();
        });
    }

    [Fact]
    public void OpensOnMenOpenClassicInTheCurrentEra_AtRecords()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Íslandsmet");
            _handler!.LastRecordsRequest.ShouldBe("/records?gender=m&ageCategory=open&equipmentType=classic");
            Pressed(cut, "Kyn").ShouldBe("Karlar");
            Pressed(cut, "Tegund búnaðar").ShouldBe("Án búnaðar");
            cut.Find(".board-ages button[aria-pressed='true']").TextContent.ShouldContain("Opinn flokkur");
            cut.Find(".board-era").GetAttribute("value").ShouldBe("isi");
            cut.FindAll(".board-old").ShouldBeEmpty();
        });
    }

    [Fact]
    public void RestoresTheBoard_FromTheAddress()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/f/junior?equipmentType=equipped", gender: "f", ageCategory: "junior");

        // Assert
        cut.WaitForAssertion(() =>
        {
            _handler!.LastRecordsRequest.ShouldBe("/records?gender=f&ageCategory=junior&equipmentType=equipped");
            Pressed(cut, "Kyn").ShouldBe("Konur");
            Pressed(cut, "Tegund búnaðar").ShouldBe("Með búnaði");
            cut.Find(".board-ages button[aria-pressed='true']").TextContent.ShouldContain("Unglingaflokkur");
        });
    }

    [Fact]
    public void LabelsAgeCategories_WithNameAndAgeRange()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/f/open", gender: "f", ageCategory: "open");

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> ages = cut.FindAll(".board-ages button");
            ages.Count.ShouldBe(7);
            ages[0].QuerySelector("small")!.TextContent.ShouldBe("allir");
            ages[1].TextContent.ShouldContain("Stúlknaflokkur");
            ages[1].QuerySelector("small")!.TextContent.ShouldBe("14-18 ára");
            ages[6].TextContent.ShouldContain("Öldungaflokkur 4");
        });
    }

    [Theory]
    [InlineData("Kyn", "Konur", "/records/f/open?equipmentType=classic&lift=bench")]
    [InlineData("Tegund búnaðar", "Með búnaði", "/records/m/open?equipmentType=equipped&lift=bench")]
    [InlineData("Aldursflokkur", "Öldungaflokkur 1", "/records/m/masters1?equipmentType=classic&lift=bench")]
    public void Switch_ReplacesTheAddress_KeepingTheLiftTab(string group, string button, string expected)
    {
        // Arrange
        Register();
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/m/open?equipmentType=classic&lift=bench", gender: "m", ageCategory: "open");
        cut.WaitForAssertion(() => cut.Find(".board-table"));

        // Act
        cut.FindAll($"[aria-label='{group}'] button").First(b => b.TextContent.Contains(button, StringComparison.Ordinal)).Click();

        // Assert
        AssertReplacedWith(expected);
    }

    [Fact]
    public void EraMenu_OpensAnOlderEra_WithItsOnlyEquipmentType()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/m/open?equipmentType=classic", gender: "m", ageCategory: "open");
        cut.WaitForAssertion(() => cut.Find(".board-era"));

        // Act
        cut.Find(".board-era").Change("fyrir-isi");

        // Assert
        AssertReplacedWith("/records/m/open?equipmentType=equipped&era=fyrir-isi");
    }

    [Fact]
    public void OlderEra_ShowsNotice_AndHidesTheEquipmentSwitch()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/m/open?equipmentType=classic&era=fyrir-isi", gender: "m", ageCategory: "open");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".board-old").TextContent.ShouldContain("Þetta eru met frá eldra tímabili, Fyrir ÍSÍ, með búnaði.");
            cut.FindAll("[aria-label='Tegund búnaðar']").ShouldBeEmpty();
            _handler!.LastRecordsRequest.ShouldBe("/records?gender=m&ageCategory=open&equipmentType=equipped&era=fyrir-isi");
            cut.FindAll(".board-new").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowCurrentRecords_ClearsTheEra()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/m/open?equipmentType=equipped&era=fyrir-isi", gender: "m", ageCategory: "open");
        cut.WaitForAssertion(() => cut.Find(".board-old"));

        // Act
        cut.Find(".board-old button").Click();

        // Assert
        AssertReplacedWith("/records/m/open?equipmentType=equipped");
    }

    [Theory]
    [InlineData(null, "Samtala")]
    [InlineData("bench", "Bekkur")]
    [InlineData("deadlift", "Rétt")]
    [InlineData("snatch", "Samtala")]
    public void PhoneTabs_OpenOnTheLiftInTheAddress(string? lift, string expected)
    {
        // Arrange
        Register();
        string query = lift is null ? string.Empty : $"&lift={lift}";

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt($"/records/m/open?equipmentType=classic{query}", gender: "m", ageCategory: "open");

        // Assert
        cut.WaitForAssertion(() => Pressed(cut, "Grein").ShouldBe(expected));
    }

    [Fact]
    public void PhoneTab_ReplacesTheAddress_WithTheLift()
    {
        // Arrange
        Register();
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");
        cut.WaitForAssertion(() => cut.Find(".board-lifts"));

        // Act
        cut.FindAll(".board-lifts button").First(b => b.TextContent.Trim() == "Beygja").Click();

        // Assert
        AssertReplacedWith("/records/m/open?equipmentType=classic&lift=squat");
    }

    [Fact]
    public void ExplainsTheNewTag_InTheCurrentEra()
    {
        // Arrange
        Register();

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> notes = cut.FindAll(".board-notes p");
            notes[0].TextContent.ShouldContain("Þyngdir í kg.");
            notes[0].TextContent.ShouldContain("Nýtt sett á síðustu þremur mánuðum.");
            notes[1].TextContent.ShouldBe("Stök grein birtist aðeins þegar metið er annað en í kraftlyftingum.");
        });
    }

    [Fact]
    public void OpensOnTheEraMarkedCurrent_WhenItIsNotLast()
    {
        // Arrange
        Register(eras: [OlderEra, CurrentEra, LaterEra]);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".board-era").GetAttribute("value").ShouldBe("isi");
            cut.FindAll(".board-old").ShouldBeEmpty();
            _handler!.LastRecordsRequest.ShouldBe("/records?gender=m&ageCategory=open&equipmentType=classic");
        });
    }

    [Fact]
    public void EraMenu_LeavesOnlyTheCurrentErasEndOpen()
    {
        // Arrange
        Register(eras: [OlderEra, CurrentEra, LaterEra]);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".board-era option")
            .Select(o => o.TextContent)
            .ShouldBe(["Fyrir ÍSÍ, 2000–2009", "ÍSÍ, 2011–", "Næsta, 2030–2099"]));
    }

    [Theory]
    [InlineData("naesta", "/records/m/open?equipmentType=equipped&era=naesta")]
    [InlineData("isi", "/records/m/open?equipmentType=equipped")]
    public void EraMenu_NamesTheEraInTheAddress_UnlessItIsCurrent(string slug, string expected)
    {
        // Arrange
        Register(eras: [OlderEra, CurrentEra, LaterEra]);
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/m/open?equipmentType=equipped&era=fyrir-isi", gender: "m", ageCategory: "open");
        cut.WaitForAssertion(() => cut.Find(".board-era"));

        // Act
        cut.Find(".board-era").Change(slug);

        // Assert
        AssertReplacedWith(expected);
    }

    [Fact]
    public void ShowCurrentRecords_TakesTheEquipmentOfTheEraMarkedCurrent()
    {
        // Arrange
        EraSummary classicOnly = CurrentEra with { HasEquippedRecords = false };
        Register(eras: [OlderEra, classicOnly, LaterEra]);
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records/m/open?equipmentType=equipped&era=fyrir-isi", gender: "m", ageCategory: "open");
        cut.WaitForAssertion(() => cut.Find(".board-old"));

        // Act
        cut.Find(".board-old button").Click();

        // Assert
        AssertReplacedWith("/records/m/open?equipmentType=classic");
    }

    [Fact]
    public void CurrentEraWithoutRecords_ListsItsWeightClassesAsWithoutRecord()
    {
        // Arrange
        EraSummary empty = CurrentEra with { HasClassicRecords = false, HasEquippedRecords = false };
        RecordEntry none = new(0, "83", "83-m", null, null, null, null, 0m, default, null, false, false);
        Register(eras: [OlderEra, empty], groups: [new("Samtala", "total", [none])]);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".board-table").TextContent.ShouldContain("83");
            cut.Find(".board-table").TextContent.ShouldContain("Ekkert met");
            Pressed(cut, "Tegund búnaðar").ShouldBe("Án búnaðar");
        });
    }

    [Theory]
    [InlineData("/records", null, null, "/records/m/open/standards?equipmentType=classic")]
    [InlineData("/records/f/junior?equipmentType=equipped&lift=bench", "f", "junior", "/records/f/junior/standards?equipmentType=equipped")]
    [InlineData("/records/m/open?era=fyrir-isi", "m", "open", "/records/m/open/standards?equipmentType=equipped&era=fyrir-isi")]
    public void LinksAdmins_ToTheStandardsOfTheSameBoard(string address, string? gender, string? ageCategory, string expected)
    {
        // Arrange
        Register(roles: ["Admin"]);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt(address, gender, ageCategory);

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement link = cut.FindAll("a").Single(a => a.TextContent.Trim() == "Breyta stöðlum");
            link.GetAttribute("href").ShouldBe(expected);
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("MeetOperator")]
    public void HidesTheStandardsLink_FromEveryoneButAdmins(string? role)
    {
        // Arrange
        Register(roles: role is null ? null : [role]);

        // Act
        IRenderedComponent<RecordBoardPage> cut = RenderAt("/records");

        // Assert
        cut.WaitForAssertion(() => cut.Find(".board-table"));
        cut.Markup.ShouldNotContain("Breyta stöðlum");
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static string? Pressed(IRenderedComponent<RecordBoardPage> cut, string group) =>
        cut.Find($"[aria-label='{group}'] button[aria-pressed='true']").TextContent.Trim();

    private static List<RecordGroup> MakeGroups()
    {
        RecordEntry entry = new(1, "83", "83-m", "Jón Jónsson", "jon-jonsson", null, null, 200m, new DateOnly(2024, 1, 1), null, false, false);
        return
        [
            new("Hnébeygja", "squat", [entry]),
            new("Bekkpressa", "bench", [entry]),
            new("Réttstöðulyfta", "deadlift", [entry]),
            new("Samtala", "total", [entry]),
            new("Bekkpressa (stök grein)", "bench-single", [entry]),
            new("Réttstöðulyfta (stök grein)", "deadlift-single", [entry]),
        ];
    }

    private void AssertReplacedWith(string expected)
    {
        BunitNavigationManager navigation = _context.Services.GetRequiredService<BunitNavigationManager>();
        navigation.Uri.ShouldBe($"http://localhost{expected}");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    private IRenderedComponent<RecordBoardPage> RenderAt(string address, string? gender = null, string? ageCategory = null)
    {
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(address);

        return _context.Render<RecordBoardPage>(parameters => parameters
            .Add(p => p.Gender, gender)
            .Add(p => p.AgeCategory, ageCategory));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(
        bool delayRecords = false,
        bool failRecords = false,
        bool failEras = false,
        List<EraSummary>? eras = null,
        List<RecordGroup>? groups = null,
        string[]? roles = null)
    {
        _handler = new BoardMockHandler(eras ?? [OlderEra, CurrentEra], groups ?? MakeGroups(), delayRecords, failRecords, failEras);
        HttpClient httpClient = new(_handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        BunitAuthorizationContext authorization = _context.AddAuthorization();

        if (roles is not null)
        {
            authorization.SetAuthorized("user").SetRoles(roles);
        }

        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
    }

    private sealed class BoardMockHandler(
        List<EraSummary> eras,
        List<RecordGroup> groups,
        bool delayRecords,
        bool failRecords,
        bool failEras) : HttpMessageHandler
    {
        public string? LastRecordsRequest { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string pathAndQuery = request.RequestUri!.PathAndQuery;

            if (pathAndQuery.StartsWith("/eras", StringComparison.Ordinal))
            {
                return failEras
                    ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(eras) };
            }

            LastRecordsRequest = pathAndQuery;

            if (failRecords)
            {
                throw new HttpRequestException("Server error");
            }

            if (delayRecords)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(groups) };
        }
    }
}
