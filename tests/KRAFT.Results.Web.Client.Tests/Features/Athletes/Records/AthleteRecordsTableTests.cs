using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Records;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Records;

public sealed class AthleteRecordsTableTests : IDisposable
{
    private const int WeightCategoryColumn = 2;
    private const int AgeCategoryColumn = 3;
    private const int DateColumn = 1;

    private readonly BunitContext _context = new();

    [Fact]
    public void WhenRendered_WeightCategoryCellShowsTextWithoutLink()
    {
        // Arrange
        AthleteRecord record = BuildRecord(weightCategory: "93 kg");

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        AngleSharp.Dom.IElement cell = DataCells(cut)[WeightCategoryColumn];
        cell.TextContent.Trim().ShouldBe("93 kg");
        cell.QuerySelectorAll("a").Length.ShouldBe(0);
    }

    [Fact]
    public void WhenRendered_GreinRowHeaderShowsDisciplineWithoutLink()
    {
        // Arrange
        AthleteRecord record = BuildRecord(type: Constants.Bench);

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        AngleSharp.Dom.IElement rowHeader = cut.Find("tbody tr th[scope=row]");
        rowHeader.TextContent.Trim().ShouldBe(Constants.Bench);
        rowHeader.QuerySelectorAll("a").Length.ShouldBe(0);
    }

    [Fact]
    public void WhenRendered_AgeCategoryCellShowsOpenLabel()
    {
        // Arrange
        AthleteRecord record = BuildRecord(ageCategory: "Opinn flokkur");

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        DataCells(cut)[AgeCategoryColumn].TextContent.Trim().ShouldBe("Opinn flokkur");
    }

    [Fact]
    public void WhenAgeCategoryIsMasters_AgeCategoryCellShowsIcelandicLabel()
    {
        // Arrange
        AthleteRecord record = BuildRecord(ageCategory: "Öldungaflokkur 1");

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        DataCells(cut)[AgeCategoryColumn].TextContent.Trim().ShouldBe("Öldungaflokkur 1");
    }

    [Fact]
    public void WhenAgeCategoryIsMaleSubJunior_AgeCategoryCellShowsDrengjaflokkur()
    {
        // Arrange
        AthleteRecord record = BuildRecord(ageCategory: "Drengjaflokkur");

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        DataCells(cut)[AgeCategoryColumn].TextContent.Trim().ShouldBe("Drengjaflokkur");
    }

    [Fact]
    public void WhenRendered_DateCellIsInDdMMyyyyFormat()
    {
        // Arrange
        AthleteRecord record = BuildRecord(date: new DateOnly(2024, 3, 15));

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        DataCells(cut)[DateColumn].TextContent.Trim().ShouldBe("15.03.2024");
    }

    [Fact]
    public void WhenRendered_WeightCellLinksToMeetWithAriaLabel()
    {
        // Arrange
        AthleteRecord record = BuildRecord(
            type: Constants.Squat,
            weight: 250.5m,
            meetSlug: "islandsmot-2024",
            meet: "Íslandsmót 2024");

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        AngleSharp.Dom.IElement valueLink = cut.Find("tbody td a");
        valueLink.GetAttribute("href").ShouldBe("/meets/islandsmot-2024");
        valueLink.GetAttribute("aria-label").ShouldBe($"{Constants.Squat} — 250,5 kg — Íslandsmót 2024");
        valueLink.TextContent.Trim().ShouldBe("250,5");
    }

    [Fact]
    public void WhenRendered_WeightFormatsWithOneDecimalIcelandicCulture()
    {
        // Arrange
        AthleteRecord record = BuildRecord(weight: 200m);

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        cut.Find("tbody td a").TextContent.Trim().ShouldBe("200,0");
    }

    [Fact]
    public void WhenIsSingleLift_GreinCellHoldsSingleLiftPill()
    {
        // Arrange
        AthleteRecord record = BuildRecord(isSingleLift: true);

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        cut.Find("tbody th[scope=row] .esc-pill--single-lift").TextContent.Trim().ShouldBe(Constants.SingeLift);
    }

    [Fact]
    public void WhenIsNotSingleLift_SingleLiftPillIsAbsent()
    {
        // Arrange
        AthleteRecord record = BuildRecord(isSingleLift: false);

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        cut.FindAll(".esc-pill--single-lift").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenIsSingleLift_AgeCategoryCellHoldsAgeAndGreinCellHoldsPill()
    {
        // Arrange
        AthleteRecord record = BuildRecord(ageCategory: "Unglingaflokkur", isSingleLift: true);

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        DataCells(cut)[AgeCategoryColumn].TextContent.Trim().ShouldBe("Unglingaflokkur");
        cut.FindAll("tbody td .esc-pill--single-lift").Count.ShouldBe(0);
        cut.FindAll("tbody th[scope=row] .esc-pill--single-lift").Count.ShouldBe(1);
    }

    [Fact]
    public void WhenRendered_MeetCellShowsMeetNameAsText()
    {
        // Arrange
        AthleteRecord record = BuildRecord(meet: "Bikarmót 2026");

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        AngleSharp.Dom.IElement cell = DataCells(cut)[4];
        cell.TextContent.Trim().ShouldBe("Bikarmót 2026");
        cell.QuerySelectorAll("a").Length.ShouldBe(0);
    }

    [Fact]
    public void WhenRendered_ColumnHeadersAreScopedInSpecifiedOrder()
    {
        // Arrange
        AthleteRecord record = BuildRecord();

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record);

        // Assert
        List<string> headers = cut.FindAll("thead th[scope=col]").Select(h => h.TextContent.Trim()).ToList();
        headers.ShouldBe(["Grein", "Þyngd", "Dags.", "Þyngdarfl.", "Aldursfl.", "Mót"]);
        cut.FindAll("thead th:not([scope=col])").Count.ShouldBe(0);
    }

    [Fact]
    public void WhenRendered_RowsKeepApiOrder()
    {
        // Arrange
        AthleteRecord total = BuildRecord(type: Constants.Total, ageCategory: "Opinn flokkur");
        AthleteRecord squatJunior = BuildRecord(type: Constants.Squat, ageCategory: "Unglingaflokkur");
        AthleteRecord squatOpen = BuildRecord(type: Constants.Squat, ageCategory: "Opinn flokkur");

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(total, squatJunior, squatOpen);

        // Assert
        List<string> rows = cut.FindAll("tbody tr")
            .Select(r => $"{r.QuerySelector("th")!.TextContent.Trim()}/{r.QuerySelectorAll("td")[AgeCategoryColumn].TextContent.Trim()}")
            .ToList();
        rows.ShouldBe([
            $"{Constants.Total}/Opinn flokkur",
            $"{Constants.Squat}/Unglingaflokkur",
            $"{Constants.Squat}/Opinn flokkur",
        ]);
    }

    [Fact]
    public void WhenClassic_HeadingCountAndScrollRegionNameClassic()
    {
        // Arrange
        AthleteRecord first = BuildRecord(type: Constants.Squat);
        AthleteRecord second = BuildRecord(type: Constants.Total);

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(isClassic: true, first, second);

        // Assert
        cut.Find("h3").TextContent.Trim().ShouldBe("Klassískt");
        AngleSharp.Dom.IElement count = cut.Find(".records-table-head .esc-pill");
        count.TextContent.Trim().ShouldBe("2 met");
        count.ClassList.ShouldContain("esc-pill--equipment-classic");
        AngleSharp.Dom.IElement region = cut.Find("[role=region]");
        region.GetAttribute("tabindex").ShouldBe("0");
        region.GetAttribute("aria-label").ShouldBe("Íslandsmet – klassískt");
        region.QuerySelectorAll("table").Length.ShouldBe(1);
    }

    [Fact]
    public void WhenEquipped_HeadingCountAndScrollRegionNameEquipped()
    {
        // Arrange
        AthleteRecord record = BuildRecord(isClassic: false);

        // Act
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(isClassic: false, record);

        // Assert
        cut.Find("h3").TextContent.Trim().ShouldBe("Með búnaði");
        AngleSharp.Dom.IElement count = cut.Find(".records-table-head .esc-pill");
        count.TextContent.Trim().ShouldBe("1 met");
        count.ClassList.ShouldContain("esc-pill--equipment-equipped");
        cut.Find("[role=region]").GetAttribute("aria-label").ShouldBe("Íslandsmet – með búnaði");
    }

    [Fact]
    public void WhenRerendered_KeepsBenchRecordsOfBothCategoriesFromTheSameLift()
    {
        // Arrange
        AthleteRecord standalone = BuildRecord(type: Constants.Bench) with { IsStandaloneDiscipline = true };
        AthleteRecord withinPowerlifting = BuildRecord(type: Constants.Bench) with { IsWithinPowerlifting = true };
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(standalone, withinPowerlifting);

        // Act
        cut.Render(parameters => parameters.Add(p => p.Records, [standalone, withinPowerlifting]));

        // Assert
        cut.FindAll("tbody tr").Count.ShouldBe(2);
    }

    [Fact]
    public void WhenRerendered_KeepsRecordsThatLookTheSame()
    {
        // Arrange
        AthleteRecord record = BuildRecord(type: Constants.Deadlift, isSingleLift: true);
        IRenderedComponent<AthleteRecordsTable> cut = RenderTable(record, record);

        // Act
        cut.Render(parameters => parameters.Add(p => p.Records, [record, record]));

        // Assert
        cut.FindAll("tbody tr").Count.ShouldBe(2);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static IReadOnlyList<AngleSharp.Dom.IElement> DataCells(IRenderedComponent<AthleteRecordsTable> cut) =>
        cut.FindAll("tbody tr:first-child td");

    private static AthleteRecord BuildRecord(
        string weightCategory = "83 kg",
        string ageCategory = "Opinn flokkur",
        string type = "Hnébeygja",
        decimal weight = 250m,
        bool isSingleLift = false,
        bool isClassic = true,
        string meetSlug = "kraftlyftingar-2024",
        string meet = "Kraftlyftingar 2024",
        DateOnly date = default)
    {
        if (date == default)
        {
            date = new DateOnly(2024, 3, 15);
        }

        return new AthleteRecord(
            Date: date,
            IsClassic: isClassic,
            IsSingleLift: isSingleLift,
            IsWithinPowerlifting: false,
            IsStandaloneDiscipline: false,
            WeightCategory: weightCategory,
            AgeCategory: ageCategory,
            Type: type,
            Weight: weight,
            Meet: meet,
            MeetSlug: meetSlug);
    }

    private IRenderedComponent<AthleteRecordsTable> RenderTable(params AthleteRecord[] records) =>
        RenderTable(isClassic: true, records);

    private IRenderedComponent<AthleteRecordsTable> RenderTable(bool isClassic, params AthleteRecord[] records) =>
        _context.Render<AthleteRecordsTable>(parameters => parameters
            .Add(p => p.IsClassic, isClassic)
            .Add(p => p.Records, records));
}
