using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records.History;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Records.History;

public sealed class RecordHistoryListTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void GroupsUnbrokenRunsByHolder_NewestFirst()
    {
        // Arrange
        List<RecordHistoryEntry> entries =
        [
            Standard(new DateOnly(2014, 1, 1), 275m),
            Lift(new DateOnly(2015, 7, 31), 280.5m, "Viktor Samúelsson", "viktor", 5.5m),
            Lift(new DateOnly(2017, 1, 29), 312.5m, "Viktor Samúelsson", "viktor", 32m),
            Lift(new DateOnly(2025, 11, 30), 320m, "Helgi Sigurðsson", "helgi", 7.5m),
            Lift(new DateOnly(2026, 6, 20), 321m, "Viktor Samúelsson", "viktor", 1m),
        ];

        // Act
        IRenderedComponent<RecordHistoryList> cut = Render(entries);

        // Assert
        cut.FindAll(".record-run-head h3").Select(h => h.TextContent.Trim())
            .ShouldBe(["Viktor Samúelsson", "Helgi Sigurðsson", "Viktor Samúelsson", "Íslenski staðallinn"]);
        cut.FindAll(".record-run-span").Select(s => s.TextContent)
            .ShouldBe(["2026", "2025", "2015–2017, 280,5 → 312,5", "2014"]);
    }

    [Fact]
    public void ListsEntriesInsideARun_NewestFirst()
    {
        // Arrange
        List<RecordHistoryEntry> entries =
        [
            Lift(new DateOnly(2015, 7, 31), 280.5m, "Viktor Samúelsson", "viktor", null),
            Lift(new DateOnly(2017, 1, 29), 312.5m, "Viktor Samúelsson", "viktor", 32m),
        ];

        // Act
        IRenderedComponent<RecordHistoryList> cut = Render(entries);

        // Assert
        cut.FindAll(".record-entry-weight").Select(w => w.TextContent).ShouldBe(["312,5", "280,5"]);
        cut.FindAll(".record-entry-date").Select(d => d.TextContent).ShouldBe(["29.01.2017", "31.07.2015"]);
    }

    [Fact]
    public void ShowsWeightGainMeetAndDate_OnEachRow()
    {
        // Act
        IRenderedComponent<RecordHistoryList> cut = Render(
            [Lift(new DateOnly(2017, 1, 29), 312.5m, "Viktor Samúelsson", "viktor", 5m)]);

        // Assert
        IElement row = cut.Find(".record-entry");
        row.QuerySelector(".record-entry-weight")!.TextContent.ShouldBe("312,5");
        row.QuerySelector(".record-entry-gain")!.TextContent.ShouldBe("+5,0");
        row.QuerySelector(".record-entry-meet a")!.GetAttribute("href").ShouldBe("/meets/meet-2017");
        row.QuerySelector(".record-entry-date")!.TextContent.ShouldBe("29.01.2017");
    }

    [Fact]
    public void ShowsNoGain_WhenGainIsAbsent()
    {
        // Act
        IRenderedComponent<RecordHistoryList> cut = Render(
            [Lift(new DateOnly(2017, 1, 29), 312.5m, "Viktor Samúelsson", "viktor", null)]);

        // Assert
        cut.Find(".record-entry-gain").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public void ShowsLifterName_OnStandardRowWithLifter()
    {
        // Arrange
        RecordHistoryEntry standardWithLifter = new(new DateOnly(2014, 1, 1), "Jón Jónsson", "jon", 200m, null, null, null, false, true, null);

        // Act
        IRenderedComponent<RecordHistoryList> cut = Render([standardWithLifter]);

        // Assert
        cut.Find(".record-entry-standard").TextContent.ShouldBe("Jón Jónsson");
    }

    [Fact]
    public void ShowsIcelandicStandard_OnStandardRowWithoutLifter()
    {
        // Act
        IRenderedComponent<RecordHistoryList> cut = Render([Standard(new DateOnly(2014, 1, 1), 275m)]);

        // Assert
        cut.Find(".record-entry-standard").TextContent.ShouldBe("Íslenski staðallinn");
    }

    [Fact]
    public void MarksTheCurrentRecordRow()
    {
        // Arrange
        RecordHistoryEntry current = Lift(new DateOnly(2017, 1, 29), 312.5m, "Viktor Samúelsson", "viktor", null) with { IsCurrent = true };

        // Act
        IRenderedComponent<RecordHistoryList> cut = Render([Standard(new DateOnly(2014, 1, 1), 275m), current]);

        // Assert
        cut.Find(".record-entry--current .record-entry-weight").TextContent.ShouldBe("312,5");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static RecordHistoryEntry Standard(DateOnly date, decimal weight) =>
        new(date, null, null, weight, null, null, null, false, true, null);

    private static RecordHistoryEntry Lift(DateOnly date, decimal weight, string athlete, string slug, decimal? gain) =>
        new(date, athlete, slug, weight, 100m, $"Meet {date.Year}", $"meet-{date.Year}", false, false, gain);

    private IRenderedComponent<RecordHistoryList> Render(List<RecordHistoryEntry> entries) =>
        _context.Render<RecordHistoryList>(parameters => parameters.Add(p => p.Entries, entries));
}
