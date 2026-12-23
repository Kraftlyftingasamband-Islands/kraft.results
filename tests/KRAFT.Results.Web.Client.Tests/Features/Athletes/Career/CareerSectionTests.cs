using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.Career;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.Career;

public sealed class CareerSectionTests : IDisposable
{
    private const string BenchSingle = $"{Constants.Bench} ({Constants.SingeLift})";

    private readonly BunitContext _context = new();

    [Fact]
    public void TableAndList_RenderTheSameRowsAndValues()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Bikarmót", date: new DateOnly(2026, 10, 17), rank: 1, recordDisciplines: [Discipline.None]),
            CareerTestData.Participation(meet: "Bekkmót", date: new DateOnly(2026, 5, 9), meetType: BenchSingle, squat: 0m, bench: 97.5m, deadlift: 0m, total: 97.5m, rank: 2),
            CareerTestData.Participation(meet: "Fallmót", date: new DateOnly(2023, 11, 4), isDisqualified: true),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        IReadOnlyList<IElement> tableRows = cut.FindAll("table tbody tr");
        IReadOnlyList<IElement> listItems = cut.FindAll("ul.career-list > li");
        tableRows.Count.ShouldBe(3);
        listItems.Count.ShouldBe(3);

        for (int i = 0; i < tableRows.Count; i++)
        {
            RowValues(tableRows[i]).ShouldBe(RowValues(listItems[i]));
        }

        RowValues(tableRows[0]).ShouldBe(
            ["17", "okt.", "2026", "1", "Bikarmót", "Klassískt", "-83 kg · Opinn flokkur · 82,50 kg", "245,0", "147,5", "310,0", "702,5", "90,01"]);
    }

    [Fact]
    public void Rows_AreOrderedNewestMeetFirst()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Kraft 2024", date: new DateOnly(2024, 3, 1)),
            CareerTestData.Participation(meet: "Kraft 2023", date: new DateOnly(2023, 3, 1)),
            CareerTestData.Participation(meet: "Bekk 2025", date: new DateOnly(2025, 3, 1), meetType: BenchSingle),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        cut.FindAll("table tbody .career-meet-link").Select(a => a.TextContent)
            .ShouldBe(["Bekk 2025", "Kraft 2024", "Kraft 2023"]);
    }

    [Fact]
    public void Tabs_ShowAlltThenEachMeetTypeAndEquipmentWithCounts()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(isClassic: false),
            CareerTestData.Participation(isClassic: true),
            CareerTestData.Participation(isClassic: true),
            CareerTestData.Participation(meetType: BenchSingle, isClassic: true),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        cut.Find(".career-tabs").GetAttribute("role").ShouldBe("tablist");
        IReadOnlyList<IElement> tabs = cut.FindAll(".career-tabs [role=tab]");
        tabs.Select(t => NormalizeSpace(t.TextContent)).ShouldBe(
        [
            "Allt 4",
            "Klassískar kraftlyftingar 2",
            "Kraftlyftingar með búnaði 1",
            $"{BenchSingle} · Klassískt 1",
        ]);
    }

    [Fact]
    public void Tabs_AlltIsSelectedByDefault()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(isClassic: false),
            CareerTestData.Participation(isClassic: true),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        cut.FindAll(".career-tabs [role=tab]").Select(t => t.GetAttribute("aria-selected"))
            .ShouldBe(["true", "false", "false"]);
    }

    [Fact]
    public void Tabs_WhenEveryRowSharesOneCombination_ShowOnlyAllt()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(),
            CareerTestData.Participation(),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        cut.FindAll(".career-tabs [role=tab]").Select(t => NormalizeSpace(t.TextContent)).ShouldBe(["Allt 2"]);
    }

    [Fact]
    public void ClickingTab_FiltersBothLayoutsAndReportsSelection()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Búnaður", isClassic: false),
            CareerTestData.Participation(meet: "Klassík", isClassic: true),
        ];
        CareerTab? reported = null;
        IRenderedComponent<CareerSection> cut = Render(participations, onChanged: tab => reported = tab);

        // Act
        cut.FindAll(".career-tabs [role=tab]")[2].Click();

        // Assert
        reported.ShouldBe(new CareerTab(Constants.Powerlifting, IsClassic: false));
        cut.FindAll("table tbody .career-meet-link").Select(a => a.TextContent).ShouldBe(["Búnaður"]);
        cut.FindAll("ul.career-list .career-meet-link").Select(a => a.TextContent).ShouldBe(["Búnaður"]);
        cut.FindAll(".career-tabs [role=tab]")[2].GetAttribute("aria-selected").ShouldBe("true");
        NormalizeSpace(cut.Find("h2#ferill").TextContent).ShouldBe("Ferill 1 mót");
    }

    [Fact]
    public void SelectedTabParameter_SelectsMatchingTab()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meet: "Búnaður", isClassic: false),
            CareerTestData.Participation(meet: "Klassík", isClassic: true),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(
            participations, selected: new CareerTab(Constants.Powerlifting, IsClassic: true));

        // Assert
        cut.FindAll("table tbody .career-meet-link").Select(a => a.TextContent).ShouldBe(["Klassík"]);
        cut.Find("[role=tab][aria-selected=true]").TextContent.ShouldContain("Klassískar kraftlyftingar");
    }

    [Fact]
    public void SelectedTabWithoutRows_FallsBackToAllt()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(isClassic: false),
            CareerTestData.Participation(isClassic: true),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(
            participations, selected: new CareerTab(BenchSingle, IsClassic: true));

        // Assert
        cut.FindAll("table tbody tr").Count.ShouldBe(2);
        NormalizeSpace(cut.Find("[role=tab][aria-selected=true]").TextContent).ShouldBe("Allt 2");
    }

    [Fact]
    public void Table_SitsInLabelledFocusableRegionWithAbbreviatedLiftHeaders()
    {
        // Arrange
        List<AthleteParticipation> participations = [CareerTestData.Participation()];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        IElement region = cut.Find(".career-table-scroll");
        region.GetAttribute("role").ShouldBe("region");
        region.GetAttribute("tabindex").ShouldBe("0");
        region.GetAttribute("aria-label").ShouldBe("Ferill");
        cut.FindAll("table thead th").Select(th => th.TextContent.Trim())
            .ShouldBe(["Dags.", "Sæti", "Mót", "HB", "BP", "RS", "Samtala", "IPF GL"]);
        cut.FindAll("table thead abbr").Select(a => a.GetAttribute("title"))
            .ShouldBe([Constants.Squat, Constants.Bench, Constants.Deadlift]);
        cut.Find("table tbody th").GetAttribute("scope").ShouldBe("row");
    }

    [Fact]
    public void RecordLift_IsHighlightedWithAccessibleTextAndLegend()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(deadlift: 195m, recordDisciplines: [Discipline.Deadlift]),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        IReadOnlyList<IElement> highlighted = cut.FindAll(".career-lift--record");
        highlighted.Count.ShouldBe(2);
        highlighted.ShouldAllBe(e => e.QuerySelector(".visually-hidden")!.TextContent == "195,0, íslandsmet");
        cut.FindAll("table tbody td")[4].QuerySelector(".career-lift--record").ShouldNotBeNull();
        cut.Find(".career-legend").TextContent.ShouldContain("Íslandsmet sett á mótinu, enn í gildi");
    }

    [Fact]
    public void Legend_IsAbsent_WhenNoLiftHoldsARecord()
    {
        // Arrange
        List<AthleteParticipation> participations = [CareerTestData.Participation()];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        cut.FindAll(".career-legend").ShouldBeEmpty();
        cut.FindAll(".career-lift--record").ShouldBeEmpty();
    }

    [Fact]
    public void DisqualifiedRow_IsFadedTaggedAndDashed()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(rank: 1, isDisqualified: true),
        ];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        IElement row = cut.Find("table tbody tr");
        row.ClassList.ShouldContain("career-row--dq");
        row.QuerySelector(".career-dq-tag")!.TextContent.ShouldBe("Úr leik");
        IElement item = cut.Find("ul.career-list > li");
        item.ClassList.ShouldContain("career-item--dq");
        item.QuerySelector(".career-dq-tag")!.TextContent.ShouldBe("Úr leik");
        row.QuerySelector(".career-rank")!.TextContent.ShouldBe("–");
        row.QuerySelectorAll(".career-table-num").Select(td => td.TextContent.Trim()).ShouldAllBe(t => t == "–");
    }

    [Theory]
    [InlineData(1, "career-rank--gold")]
    [InlineData(2, "career-rank--silver")]
    [InlineData(3, "career-rank--bronze")]
    public void MedalRanks_GetMedalColour(int rank, string expectedClass)
    {
        // Arrange
        List<AthleteParticipation> participations = [CareerTestData.Participation(rank: rank)];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        cut.FindAll(".career-rank").ShouldAllBe(e => e.ClassList.Contains(expectedClass));
    }

    [Fact]
    public void OtherRank_HasNoMedalColour()
    {
        // Arrange
        List<AthleteParticipation> participations = [CareerTestData.Participation(rank: 9)];

        // Act
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Assert
        cut.FindAll(".career-rank").ShouldAllBe(e => e.ClassName == "career-rank" && e.TextContent == "9");
    }

    [Fact]
    public void WhenRerendered_KeepsBothEntriesOfTheSameMeet()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            CareerTestData.Participation(meetSlug: "bekkmot-2024", ageCategory: "Opinn flokkur"),
            CareerTestData.Participation(meetSlug: "bekkmot-2024", ageCategory: "Öldungaflokkur 1"),
        ];
        IRenderedComponent<CareerSection> cut = Render(participations);

        // Act
        cut.Render(parameters => parameters.Add(p => p.Participations, participations));

        // Assert
        cut.FindAll("table tbody tr").Count.ShouldBe(2);
        cut.FindAll("ul.career-list > li").Count.ShouldBe(2);
    }

    public void Dispose() => _context.Dispose();

    private static string NormalizeSpace(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // Visible values in reading order, with the record's screen-reader suffix left out so
    // both layouts compare on what is shown.
    private static List<string> RowValues(IElement container)
    {
        List<string> values = [];
        IElement date = container.QuerySelector(".career-date")!;
        values.Add(date.QuerySelector(".career-date-day")!.TextContent);
        values.Add(date.QuerySelector(".career-date-month")!.TextContent);
        values.Add(date.QuerySelector(".career-date-year")!.TextContent);
        values.Add(container.QuerySelector(".career-rank")!.TextContent);
        values.Add(container.QuerySelector(".career-meet-link")!.TextContent);
        values.Add(container.QuerySelector(".career-meta .esc-pill")!.TextContent);
        values.Add(container.QuerySelector(".career-meta > span:not(.esc-pill)")!.TextContent);
        values.AddRange(container.QuerySelectorAll(".career-lift")
            .Select(l => (l.QuerySelector("[aria-hidden=true]") ?? l).TextContent.Trim()));
        values.Add((container.QuerySelector(".career-table-points") ?? container.QuerySelector(".career-item-points"))!.TextContent.Trim());
        return values;
    }

    private IRenderedComponent<CareerSection> Render(
        IReadOnlyList<AthleteParticipation> participations,
        CareerTab? selected = null,
        Action<CareerTab?>? onChanged = null) =>
        _context.Render<CareerSection>(parameters => parameters
            .Add(p => p.Participations, participations)
            .Add(p => p.SelectedTab, selected)
            .Add(p => p.SelectedTabChanged, (CareerTab? tab) => onChanged?.Invoke(tab)));
}
