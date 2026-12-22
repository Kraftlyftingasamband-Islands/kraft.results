using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Web.Client.Features.Clubs.Components.Records;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Clubs.Records;

public sealed class ClubRecordSectionTests : IDisposable
{
    private readonly BunitContext _context = new();

    public ClubRecordSectionTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = "https://example.com/images" })
            .Build();
        _context.Services.AddSingleton(configuration);
        _context.AddAuthorization();
    }

    [Fact]
    public void Heading_CountsEveryRecordOfEveryHolder()
    {
        // Act
        IRenderedComponent<ClubRecordSection> cut = Render(new ClubRecords([Holder("Anna", 3), Holder("Jón", 2)]));

        // Assert
        cut.WaitForAssertion(() => cut.Find("#islandsmet h2").TextContent.ShouldBe("Gildandi Íslandsmet (5)"));
    }

    [Fact]
    public void HolderRow_ShowsNameLinkLiftsAndRecordCount()
    {
        // Act
        IRenderedComponent<ClubRecordSection> cut = Render(new ClubRecords([Holder("Anna", 3) with { Lifts = ["Hnébeygja", "Bekkpressa", "Samtala"] }]));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement summary = cut.Find(".record-holder-summary");
            IElement name = summary.QuerySelector(".record-holder-name")!;
            name.TextContent.ShouldBe("Anna");
            name.GetAttribute("href").ShouldBe("/athletes/anna");
            summary.QuerySelector(".athlete-photo").ShouldNotBeNull();
            summary.QuerySelector(".record-holder-lifts")!.TextContent.ShouldBe("Hnébeygja, Bekkpressa, Samtala");
            summary.QuerySelector(".record-holder-count")!.TextContent.ShouldBe("3 met");
        });
    }

    [Fact]
    public void ShowsFirstFiveHolders_AndButtonShowsTheRest()
    {
        // Arrange
        IRenderedComponent<ClubRecordSection> cut = Render(new ClubRecords([.. Enumerable.Range(0, 7).Select(i => Holder($"Lifter{i}", 7 - i))]));
        cut.WaitForAssertion(() => cut.FindAll(".record-holder").Count.ShouldBe(5));

        // Act
        IElement button = cut.Find(".club-records-all");
        button.TextContent.ShouldBe("Sýna alla methafa (7)");
        button.Click();

        // Assert
        cut.FindAll(".record-holder-name").Select(n => n.TextContent).ShouldBe([.. Enumerable.Range(0, 7).Select(i => $"Lifter{i}")]);
        cut.FindAll(".club-records-all").Count.ShouldBe(0);
    }

    [Fact]
    public void HasNoShowAllButton_WithFiveHolders()
    {
        // Act
        IRenderedComponent<ClubRecordSection> cut = Render(new ClubRecords([.. Enumerable.Range(0, 5).Select(i => Holder($"Lifter{i}", 1))]));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".record-holder").Count.ShouldBe(5));
        cut.FindAll(".club-records-all").Count.ShouldBe(0);
    }

    [Fact]
    public void HolderRecords_AreGroupedClassicThenEquipped()
    {
        // Arrange
        ClubRecordHolder holder = Holder("Anna", 0) with
        {
            Records =
            [
                new ClubRecord("Bekkpressa (stök grein)", true, 65m, "52", "Öldungaflokkur I", new DateOnly(2019, 1, 27), "rig-2019"),
                new ClubRecord("Réttstöðulyfta", false, 168.5m, "57", "Opinn flokkur", new DateOnly(2018, 6, 9), "islandsmot-2018"),
            ],
        };

        // Act
        IRenderedComponent<ClubRecordSection> cut = Render(new ClubRecords([holder]));

        // Assert
        cut.WaitForAssertion(() =>
        {
            IReadOnlyList<IElement> rows = cut.FindAll(".record-holder-table tbody tr");
            rows.Select(r => string.Join("|", r.Children.Select(c => c.TextContent.Trim()))).ShouldBe(
            [
                "Klassískt",
                "Bekkpressa (stök grein)|65,0|52|Öldungaflokkur I|27.01.2019",
                "Með búnaði",
                "Réttstöðulyfta|168,5|57|Opinn flokkur|09.06.2018",
            ]);
            rows[1].QuerySelector("a")!.GetAttribute("href").ShouldBe("/meets/rig-2019");
            rows[3].QuerySelector("a")!.GetAttribute("href").ShouldBe("/meets/islandsmot-2018");
        });
    }

    [Fact]
    public void HolderRecords_HaveNoEquippedGroup_WhenAllAreClassic()
    {
        // Act
        IRenderedComponent<ClubRecordSection> cut = Render(new ClubRecords([Holder("Anna", 2)]));

        // Assert
        cut.WaitForAssertion(() =>
            cut.FindAll(".record-holder-group").Select(g => g.TextContent.Trim()).ShouldBe(["Klassískt"]));
    }

    [Fact]
    public void RendersNoSection_WhenClubHoldsNoRecords()
    {
        // Arrange
        ClubRecords? loaded = null;

        // Act
        IRenderedComponent<ClubRecordSection> cut = Render(new ClubRecords([]), r => loaded = r);

        // Assert
        cut.WaitForAssertion(() => loaded.ShouldNotBeNull());
        cut.FindAll("#islandsmet").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static ClubRecordHolder Holder(string name, int recordCount) =>
        new(
            name.ToLowerInvariant(),
            name,
            null,
            ["Hnébeygja"],
            [.. Enumerable.Range(0, recordCount).Select(i => new ClubRecord("Hnébeygja", true, 100m + i, "83", "Opinn flokkur", new DateOnly(2024, 5, 1), "mot"))]);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private IRenderedComponent<ClubRecordSection> Render(ClubRecords records, Action<ClubRecords>? onLoaded = null)
    {
        HttpClient httpClient = new(new RecordsHandler(records)) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);

        return _context.Render<ClubRecordSection>(p => p
            .Add(c => c.Slug, "thor")
            .Add(c => c.OnLoaded, onLoaded ?? (_ => { })));
    }

    private sealed class RecordsHandler(ClubRecords records) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(records) });
    }
}
