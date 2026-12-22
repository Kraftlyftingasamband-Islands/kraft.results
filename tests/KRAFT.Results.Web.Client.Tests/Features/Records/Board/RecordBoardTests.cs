using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records;
using KRAFT.Results.Web.Client.Features.Records.Board;
using KRAFT.Results.Web.Client.Features.Records.History;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Records.Board;

public sealed class RecordBoardTests : IDisposable
{
    private static readonly DateOnly RecordDate = new(2025, 10, 4);
    private static readonly RecordBoardAddress Address = new("m", "open", "classic", null);

    private readonly BunitContext _context = new();

    [Fact]
    public void HeadsColumns_WithWeightClassAndLifts()
    {
        // Arrange
        List<RecordGroup> groups = Groups(bench: Held(120m));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        cut.FindAll(".board-table thead th").Select(th => th.TextContent).ShouldBe(
            ["Flokkur", "Hnébeygja", "Bekkpressa", "Réttstöðulyfta", "Samtala"]);
        cut.FindAll(".board-table tbody tr").Count.ShouldBe(1);
    }

    [Fact]
    public void ShowsRecord_WithWeightLinkHolderLinkAndDate()
    {
        // Arrange
        List<RecordGroup> groups = Groups(squat: Held(262.5m));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        IElement cell = DesktopCell(cut, 0);
        IElement weight = cell.QuerySelector(".board-weight a")!;
        weight.TextContent.ShouldBe("262,5");
        weight.GetAttribute("href").ShouldBe("/records/m/open/83-m/squat?equipmentType=classic");
        IElement holder = cell.QuerySelector(".board-holder a")!;
        holder.TextContent.ShouldBe("Jón Jónsson");
        holder.GetAttribute("href").ShouldBe("/athletes/jon-jonsson");
        cell.QuerySelector(".board-date")!.TextContent.ShouldBe("04.10.2025");
    }

    [Fact]
    public void LeavesSingleLiftOut_WhenItIsTheFullMeetRecord()
    {
        // Arrange
        List<RecordGroup> groups = Groups(bench: Held(120m), benchSingle: Held(120m));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        DesktopCell(cut, 1).QuerySelector(".board-single").ShouldBeNull();
    }

    [Fact]
    public void ShowsSingleLift_WhenItIsHeavier()
    {
        // Arrange
        List<RecordGroup> groups = Groups(bench: Held(120m), benchSingle: Held(125m, athlete: "Páll Pálsson", slug: "pall-palsson", date: new DateOnly(2026, 1, 18)));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        IElement single = DesktopCell(cut, 1).QuerySelector(".board-single")!;
        IElement link = single.QuerySelector("a")!;
        link.TextContent.ShouldBe("Stök grein 125,0");
        link.GetAttribute("href").ShouldBe("/records/m/open/83-m/bench-single?equipmentType=classic");
        single.TextContent.ShouldContain("Páll Pálsson, 18.01.2026");
    }

    [Fact]
    public void ShowsSingleLift_WhenSameWeightIsHeldByAnotherLifter()
    {
        // Arrange
        List<RecordGroup> groups = Groups(deadlift: Held(300m), deadliftSingle: Held(300m, athlete: "Páll Pálsson", slug: "pall-palsson"));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        IElement link = DesktopCell(cut, 2).QuerySelector(".board-single a")!;
        link.TextContent.ShouldBe("Stök grein 300,0");
        link.GetAttribute("href").ShouldBe("/records/m/open/83-m/deadlift-single?equipmentType=classic");
    }

    [Fact]
    public void ShowsSingleLift_WhenSameWeightAndLifterOnAnotherDate()
    {
        // Arrange
        List<RecordGroup> groups = Groups(bench: Held(120m), benchSingle: Held(120m, date: new DateOnly(2026, 2, 1)));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        DesktopCell(cut, 1).QuerySelector(".board-single")!.TextContent.ShouldContain("01.02.2026");
    }

    [Fact]
    public void ShowsSingleLift_UnderNoRecord_WhenOnlyTheSingleLiftRecordExists()
    {
        // Arrange
        List<RecordGroup> groups = Groups(benchSingle: Held(110m));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        IElement cell = DesktopCell(cut, 1);
        cell.QuerySelector(".board-date")!.TextContent.ShouldBe("Ekkert met");
        cell.QuerySelector(".board-single a")!.TextContent.ShouldBe("Stök grein 110,0");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void ShowsNoRecord_WithoutLink_ForAnEmptySlotOrAStandardOfZeroOrLess(int? standardWeight)
    {
        // Arrange
        RecordEntry? squat = standardWeight is null ? null : Standard(standardWeight.Value, default);
        List<RecordGroup> groups = Groups(squat: squat);

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        IElement cell = DesktopCell(cut, 0);
        cell.QuerySelector(".board-weight")!.TextContent.Trim().ShouldBe("–");
        cell.QuerySelector(".board-date")!.TextContent.ShouldBe("Ekkert met");
        cell.QuerySelectorAll("a").ShouldBeEmpty();
        cut.Markup.ShouldNotContain("0,0");
        cut.Markup.ShouldNotContain("0001");
    }

    [Fact]
    public void ShowsStandard_InGrey_LinkedToItsRecordPage()
    {
        // Arrange
        List<RecordGroup> groups = Groups(total: Standard(500m, new DateOnly(2019, 1, 1)));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups);

        // Assert
        IElement cell = DesktopCell(cut, 3);
        IElement weight = cell.QuerySelector(".board-weight a.board-standard")!;
        weight.TextContent.ShouldBe("500,0");
        weight.GetAttribute("href").ShouldBe("/records/m/open/83-m/total?equipmentType=classic");
        cell.QuerySelector(".board-holder")!.TextContent.ShouldBe("Íslenski staðallinn");
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void TagsRecord_AsNew_OnlyWhenTheApiFlagsIt(bool isNew, int expected)
    {
        // Arrange
        List<RecordGroup> groups = Groups(squat: Held(200m, isNew: isNew));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups, isCurrentEra: false);

        // Assert
        DesktopCell(cut, 0).QuerySelectorAll(".board-new").Length.ShouldBe(expected);
    }

    [Fact]
    public void LeavesNewTagNoteOut_InAnOlderEra()
    {
        // Arrange
        List<RecordGroup> groups = Groups(squat: Held(200m));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups, isCurrentEra: false);

        // Assert
        cut.Find(".board-notes p").TextContent.Trim().ShouldBe("Þyngdir í kg.");
    }

    [Fact]
    public void PhoneRows_ShowTheSelectedLift()
    {
        // Arrange
        List<RecordGroup> groups = Groups(squat: Held(200m), bench: Held(120m, isNew: true), benchSingle: Held(125m));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups, lift: RecordLift.Bench);

        // Assert
        IElement row = cut.Find(".board-rows .board-row");
        row.QuerySelector(".board-class")!.TextContent.ShouldBe("83");
        row.QuerySelector(".board-weight a")!.TextContent.ShouldBe("120,0");
        row.QuerySelector(".board-weight .board-new")!.TextContent.ShouldBe("Nýtt");
        row.QuerySelector(".board-holder a")!.TextContent.ShouldBe("Jón Jónsson");
        row.QuerySelector(".board-single a")!.TextContent.ShouldBe("Stök grein 125,0");
        cut.Find(".board-lifts button[aria-pressed='true']").TextContent.Trim().ShouldBe("Bekkur");
    }

    [Fact]
    public void PhoneRows_ShowNoRecord_ForAnEmptySlot()
    {
        // Arrange
        List<RecordGroup> groups = Groups(squat: Held(200m));

        // Act
        IRenderedComponent<RecordBoard> cut = Render(groups, lift: RecordLift.Total);

        // Assert
        IElement row = cut.Find(".board-rows .board-row");
        row.QuerySelector(".board-weight")!.TextContent.Trim().ShouldBe("–");
        row.QuerySelector(".board-date")!.TextContent.ShouldBe("Ekkert met");
        row.QuerySelectorAll("a").ShouldBeEmpty();
    }

    [Fact]
    public void PhoneTab_ReportsTheChosenLift()
    {
        // Arrange
        RecordLift? chosen = null;
        IRenderedComponent<RecordBoard> cut = _context.Render<RecordBoard>(parameters => parameters
            .Add(p => p.Rows, RecordBoardRow.FromGroups(Groups(squat: Held(200m))))
            .Add(p => p.Board, Address)
            .Add(p => p.SelectedLift, RecordLift.Total)
            .Add(p => p.OnLiftSelected, (RecordLift lift) => chosen = lift));

        // Act
        cut.FindAll(".board-lifts button").First(b => b.TextContent.Trim() == "Rétt").Click();

        // Assert
        chosen.ShouldBe(RecordLift.Deadlift);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static RecordEntry Held(
        decimal weight,
        string athlete = "Jón Jónsson",
        string slug = "jon-jonsson",
        DateOnly? date = null,
        bool isNew = false) =>
        new(1, "83", "83-m", athlete, slug, 1990, 82.5m, weight, date ?? RecordDate, "im-2025", false, isNew);

    private static RecordEntry Standard(decimal weight, DateOnly date) =>
        new(2, "83", "83-m", null, null, null, null, weight, date, null, true, false);

    private static RecordEntry Placeholder() =>
        new(0, "83", "83-m", null, null, null, null, 0m, default, null, false, false);

    private static List<RecordGroup> Groups(
        RecordEntry? squat = null,
        RecordEntry? bench = null,
        RecordEntry? deadlift = null,
        RecordEntry? total = null,
        RecordEntry? benchSingle = null,
        RecordEntry? deadliftSingle = null) =>
    [
        new("Hnébeygja", "squat", [squat ?? Placeholder()]),
        new("Bekkpressa", "bench", [bench ?? Placeholder()]),
        new("Réttstöðulyfta", "deadlift", [deadlift ?? Placeholder()]),
        new("Samtala", "total", [total ?? Placeholder()]),
        new("Bekkpressa (stök grein)", "bench-single", [benchSingle ?? Placeholder()]),
        new("Réttstöðulyfta (stök grein)", "deadlift-single", [deadliftSingle ?? Placeholder()]),
    ];

    private static IElement DesktopCell(IRenderedComponent<RecordBoard> cut, int liftIndex) =>
        cut.FindAll(".board-table tbody tr")[0].QuerySelectorAll("td")[liftIndex];

    private IRenderedComponent<RecordBoard> Render(List<RecordGroup> groups, bool isCurrentEra = true, RecordLift? lift = null) =>
        _context.Render<RecordBoard>(parameters => parameters
            .Add(p => p.Rows, RecordBoardRow.FromGroups(groups))
            .Add(p => p.Board, Address)
            .Add(p => p.SelectedLift, lift ?? RecordLift.Total)
            .Add(p => p.IsCurrentEra, isCurrentEra));
}
