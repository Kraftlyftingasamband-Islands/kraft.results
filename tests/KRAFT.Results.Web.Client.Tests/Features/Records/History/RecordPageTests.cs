using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records.History;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Records.History;

public sealed class RecordPageTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 22);

    private readonly BunitContext _context = new();
    private RecordMockHandler? _handler;

    [Fact]
    public void RequestsTheSlotHistory_WithEquipmentAndEra()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse());

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("bench-single", equipmentType: "equipped", era: "fyrir-isi");

        // Assert
        cut.WaitForAssertion(() => _handler!.LastPathAndQuery
            .ShouldBe("/records/m/open/83-m/bench-single/history?equipmentType=equipped&era=fyrir-isi"));
    }

    [Fact]
    public void ShowsHeading_WithBaseLiftAndWeightClass()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(lift: "bench-single"));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("bench-single");

        // Assert
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.ShouldBe("Bekkpressa í 83 kg flokki"));
    }

    [Fact]
    public void LinksBreadcrumbToTheBoard_WithSameEquipmentEraAndLift()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(era: "fyrir-isi", equipmentType: "equipped"));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("squat");

        // Assert
        cut.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement crumb = cut.Find(".record-crumb a");
            crumb.TextContent.ShouldBe("Íslandsmet: Karlar, opinn flokkur, með búnaði");
            crumb.GetAttribute("href").ShouldBe("/records/m/open?equipmentType=equipped&era=fyrir-isi&lift=squat");
        });
    }

    [Fact]
    public void LinksBreadcrumbToTheFullMeetTab_FromASingleLiftRecord()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(lift: "deadlift-single"));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("deadlift-single");

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find(".record-crumb a").GetAttribute("href").ShouldBe("/records/m/open?equipmentType=classic&lift=deadlift"));
    }

    [Fact]
    public void LiftTabs_LeaveEraOut_InTheCurrentEra()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(lift: "bench-single"));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("bench-single");

        // Assert
        cut.WaitForAssertion(() =>
        {
            List<AngleSharp.Dom.IElement> tabs = [.. cut.FindAll(".record-lifts a")];
            tabs.Select(t => t.GetAttribute("href")).ShouldBe(
            [
                "/records/m/open/83-m/squat?equipmentType=classic",
                "/records/m/open/83-m/bench?equipmentType=classic",
                "/records/m/open/83-m/deadlift?equipmentType=classic",
                "/records/m/open/83-m/total?equipmentType=classic",
            ]);
            tabs.Select(t => t.QuerySelector(".record-lift-short")!.TextContent).ShouldBe(["Beygja", "Bekkur", "Rétt", "Samtala"]);
            cut.Find(".record-lifts a[aria-current='page'] .record-lift-name").TextContent.ShouldBe("Bekkpressa");
        });
    }

    [Theory]
    [InlineData("bench", "Í kraftlyftingum")]
    [InlineData("bench-single", "Stök grein")]
    [InlineData("deadlift-single", "Stök grein")]
    public void OffersFullMeetAndSingleLift_ForBenchAndDeadlift(string lift, string selected)
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(lift: lift));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage(lift);

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find("nav[aria-label='Keppnisgrein'] a[aria-current='page']").TextContent.ShouldBe(selected));
    }

    [Theory]
    [InlineData("squat")]
    [InlineData("total")]
    public void OffersNoSingleLiftSwitch_ForSquatAndTotal(string lift)
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(lift: lift));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage(lift);

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").ShouldNotBeNull();
            cut.FindAll("nav[aria-label='Keppnisgrein']").ShouldBeEmpty();
        });
    }

    [Fact]
    public void LinksPreviousAndNextWeightClass_ForTheSameLift()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(
            lift: "deadlift-single",
            previous: new RecordWeightClass("74-m", "74"),
            next: new RecordWeightClass("93-m", "93")));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("deadlift-single");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".record-pn a[rel='prev']").GetAttribute("href").ShouldBe("/records/m/open/74-m/deadlift-single?equipmentType=classic");
            cut.Find(".record-pn a[rel='prev']").TextContent.ShouldBe("‹ 74 kg");
            cut.Find(".record-pn a[rel='next']").GetAttribute("href").ShouldBe("/records/m/open/93-m/deadlift-single?equipmentType=classic");
        });
    }

    [Fact]
    public void DisablesPreviousAndNext_AtTheEnds()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse());

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("squat");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".record-pn a").ShouldBeEmpty();
            cut.FindAll(".record-pn span[aria-disabled='true']").Count.ShouldBe(2);
        });
    }

    [Fact]
    public void DrawsChart_WithTwoOrMoreEntries()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(entries: [Entry(2019, 600m, isCurrent: false), Entry(2024, 728m, isCurrent: true)]));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("total");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".record-chart h2").TextContent.ShouldBe("Þróun metsins");
            cut.Find(".record-chart-svg--wide").GetAttribute("aria-label").ShouldBe("Metið fór úr 600,0 í 728,0 kg");
        });
    }

    [Fact]
    public void DrawsStandardPointHollow()
    {
        // Arrange
        RecordHistoryEntry standard = new(new DateOnly(2014, 1, 1), null, null, 605m, null, null, null, false, true, null);
        Register(HttpStatusCode.OK, MakeResponse(entries: [standard, Entry(2024, 728m, isCurrent: true)]));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("total");

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".record-chart-svg--wide .record-chart-dot--standard").Count.ShouldBe(1));
    }

    [Fact]
    public void DrawsNoChart_WithOneEntry()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(entries: [Entry(2024, 728m, isCurrent: true)]));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("total");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".record-current").ShouldNotBeNull();
            cut.FindAll(".record-chart").ShouldBeEmpty();
            cut.FindAll(".record-entry").Count.ShouldBe(1);
        });
    }

    [Fact]
    public void ShowsNoRecord_AndKeepsNavigation_WhenSlotHasNoEntries()
    {
        // Arrange
        Register(HttpStatusCode.OK, MakeResponse(entries: [], next: new RecordWeightClass("93-m", "93")));

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("squat");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".empty-state").TextContent.ShouldBe("Ekkert met");
            cut.FindAll(".record-lifts a").Count.ShouldBe(4);
            cut.Find(".record-pn a[rel='next']").ShouldNotBeNull();
            cut.FindAll(".record-current").ShouldBeEmpty();
            cut.FindAll(".record-history").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsNotFound_WhenApiReturnsNotFound()
    {
        // Arrange
        Register(HttpStatusCode.NotFound, null);

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("snatch");

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldContain("Met fannst ekki."));
    }

    [Fact]
    public void ShowsError_WhenApiReturnsBadRequest()
    {
        // Arrange
        Register(HttpStatusCode.BadRequest, null);

        // Act
        IRenderedComponent<RecordPage> cut = RenderPage("squat");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").TextContent.ShouldContain("Villa kom upp við að sækja met.");
            cut.Find(".retry-btn").ShouldNotBeNull();
        });
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler?.Dispose();
    }

    private static RecordHistoryEntry Entry(int year, decimal weight, bool isCurrent) =>
        new(new DateOnly(year, 3, 1), "Jón Jónsson", "jon-jonsson", weight, 82m, $"ÍM {year}", $"im-{year}", isCurrent, false, null);

    private static RecordHistoryResponse MakeResponse(
        string lift = "squat",
        string equipmentType = "classic",
        string? era = null,
        RecordWeightClass? previous = null,
        RecordWeightClass? next = null,
        IReadOnlyList<RecordHistoryEntry>? entries = null)
    {
        IReadOnlyList<RecordHistoryEntry> resolvedEntries = entries ?? [Entry(2024, 728m, isCurrent: true)];

        return new RecordHistoryResponse(
            "m",
            "open",
            equipmentType,
            era,
            new RecordWeightClass("83-m", "83"),
            lift,
            Today,
            previous,
            next,
            resolvedEntries.LastOrDefault(e => e.IsCurrent),
            resolvedEntries);
    }

    private IRenderedComponent<RecordPage> RenderPage(string lift, string? equipmentType = null, string? era = null)
    {
        NavigationManager navigation = _context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(navigation.GetUriWithQueryParameters(
            $"/records/m/open/83-m/{lift}",
            new Dictionary<string, object?> { ["equipmentType"] = equipmentType, ["era"] = era }));

        return _context.Render<RecordPage>(parameters => parameters
            .Add(p => p.Gender, "m")
            .Add(p => p.AgeCategory, "open")
            .Add(p => p.WeightClass, "83-m")
            .Add(p => p.Lift, lift));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void Register(HttpStatusCode status, RecordHistoryResponse? response)
    {
        _handler = new(status, response);
        HttpClient httpClient = new(_handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization();
    }

    private sealed class RecordMockHandler(HttpStatusCode status, RecordHistoryResponse? response) : HttpMessageHandler
    {
        public string? LastPathAndQuery { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastPathAndQuery = request.RequestUri?.PathAndQuery;

            HttpResponseMessage message = new(status);
            if (response is not null)
            {
                message.Content = JsonContent.Create(response);
            }

            return Task.FromResult(message);
        }
    }
}
