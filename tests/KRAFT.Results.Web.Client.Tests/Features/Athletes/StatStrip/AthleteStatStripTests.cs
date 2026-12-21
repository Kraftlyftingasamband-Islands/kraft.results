using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Features.Athletes.Components.StatStrip;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Athletes.StatStrip;

public sealed class AthleteStatStripTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void MeetsCell_CountsAllParticipations_IncludingDisqualified()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Build(rank: 1),
            Build(rank: 0, isDisqualified: true),
            Build(rank: 4),
        ];

        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip(participations);

        // Assert
        CellValue(cut, "Mót").ShouldBe("3");
    }

    [Fact]
    public void RecordsCell_ShowsRecordCount()
    {
        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip([Build()], recordCount: 6);

        // Assert
        CellValue(cut, "Íslandsmet").ShouldBe("6");
    }

    [Fact]
    public void RecordsCell_IsAbsent_WhenNoRecords()
    {
        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip([Build()], recordCount: 0);

        // Assert
        FindCell(cut, "Íslandsmet").ShouldBeNull();
    }

    [Fact]
    public void MedalsCell_CountsGoldSilverBronze_WithTextAlternatives()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Build(rank: 1),
            Build(rank: 1, meetType: Constants.Bench),
            Build(rank: 2),
            Build(rank: 3),
            Build(rank: 4),
        ];

        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip(participations);

        // Assert
        IElement cell = FindCell(cut, "Verðlaun").ShouldNotBeNull();
        cell.QuerySelector(".stat-medal--gold .stat-medal-count")!.TextContent.ShouldBe("2");
        cell.QuerySelector(".stat-medal--silver .stat-medal-count")!.TextContent.ShouldBe("1");
        cell.QuerySelector(".stat-medal--bronze .stat-medal-count")!.TextContent.ShouldBe("1");
        cell.QuerySelector(".stat-medal--gold .visually-hidden")!.TextContent.Trim().ShouldBe("gull");
        cell.QuerySelector(".stat-medal--silver .visually-hidden")!.TextContent.Trim().ShouldBe("silfur");
        cell.QuerySelector(".stat-medal--bronze .visually-hidden")!.TextContent.Trim().ShouldBe("brons");
        cell.QuerySelector(".stat-medal--gold .stat-medal-dot")!.GetAttribute("aria-hidden").ShouldBe("true");
    }

    [Fact]
    public void MedalsCell_ExcludesDisqualifiedParticipations()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Build(rank: 1),
            Build(rank: 1, isDisqualified: true),
        ];

        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip(participations);

        // Assert
        IElement cell = FindCell(cut, "Verðlaun").ShouldNotBeNull();
        cell.QuerySelector(".stat-medal--gold .stat-medal-count")!.TextContent.ShouldBe("1");
    }

    [Fact]
    public void MedalsCell_OmitsColourWithZeroCount()
    {
        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip([Build(rank: 2)]);

        // Assert
        IElement cell = FindCell(cut, "Verðlaun").ShouldNotBeNull();
        cell.QuerySelector(".stat-medal--gold").ShouldBeNull();
        cell.QuerySelector(".stat-medal--bronze").ShouldBeNull();
        cell.QuerySelector(".stat-medal--silver").ShouldNotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(int.MaxValue)]
    public void MedalsCell_IsAbsent_WhenNoRankIsAMedal(int rank)
    {
        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip([Build(rank: rank)]);

        // Assert
        FindCell(cut, "Verðlaun").ShouldBeNull();
    }

    [Fact]
    public void PointsCell_ShowsHighestIpfPointsAcrossPowerliftingMeets()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Build(ipfPoints: 85.87m),
            Build(ipfPoints: 90.01m),
            Build(ipfPoints: 120m, meetType: Constants.Bench),
            Build(ipfPoints: 110m, isDisqualified: true),
        ];

        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip(participations);

        // Assert
        CellValue(cut, "Hæstu IPF GL-stig").ShouldBe("90,01");
    }

    [Fact]
    public void PointsCell_IsAbsent_WhenNoPowerliftingPoints()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Build(ipfPoints: null),
            Build(ipfPoints: 0m),
            Build(ipfPoints: 120m, meetType: Constants.Bench),
        ];

        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip(participations);

        // Assert
        FindCell(cut, "Hæstu IPF GL-stig").ShouldBeNull();
    }

    [Fact]
    public void CareerCell_ShowsFirstToLastYear()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Build(date: new DateOnly(2026, 10, 17)),
            Build(date: new DateOnly(2019, 2, 23)),
            Build(date: new DateOnly(2023, 3, 18), isDisqualified: true),
        ];

        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip(participations);

        // Assert
        CellValue(cut, "Ferill").ShouldBe("2019–2026");
    }

    [Fact]
    public void CareerCell_ShowsSingleYear_WhenFirstAndLastAreEqual()
    {
        // Arrange
        List<AthleteParticipation> participations =
        [
            Build(date: new DateOnly(2026, 3, 14)),
            Build(date: new DateOnly(2026, 10, 17)),
        ];

        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip(participations);

        // Assert
        CellValue(cut, "Ferill").ShouldBe("2026");
    }

    [Fact]
    public void Strip_ShowsOnlyRecordsCell_WhenNoParticipations()
    {
        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip([], recordCount: 2);

        // Assert
        List<string> terms = cut.FindAll("dt").Select(e => e.TextContent.Trim()).ToList();
        terms.ShouldBe(["Íslandsmet"]);
    }

    [Fact]
    public void Strip_IsAbsent_WhenNoCellHasData()
    {
        // Act
        IRenderedComponent<AthleteStatStrip> cut = RenderStrip([], recordCount: 0);

        // Assert
        cut.FindAll("dl").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static AthleteParticipation Build(
        int rank = 5,
        bool isDisqualified = false,
        string meetType = Constants.Powerlifting,
        decimal? ipfPoints = null,
        DateOnly date = default) => new(
        Date: date == default ? new DateOnly(2024, 3, 15) : date,
        Meet: "Mót",
        MeetSlug: "mot",
        MeetType: meetType,
        Club: null,
        ClubSlug: null,
        Rank: rank,
        WeightCategory: "-76",
        AgeCategory: "Opinn flokkur",
        BodyWeight: 74.6m,
        Squat: 0m,
        Benchpress: 0m,
        Deadlift: 0m,
        Total: 0m,
        Wilks: 0m,
        IpfPoints: ipfPoints,
        IsDisqualified: isDisqualified,
        IsClassic: true,
        CurrentRecordDisciplines: []);

    private static IElement? FindCell(IRenderedComponent<AthleteStatStrip> cut, string term) =>
        cut.FindAll(".stat-cell").SingleOrDefault(c => c.QuerySelector("dt")?.TextContent.Trim() == term);

    private static string CellValue(IRenderedComponent<AthleteStatStrip> cut, string term) =>
        FindCell(cut, term).ShouldNotBeNull().QuerySelector("dd")!.TextContent.Trim();

    private IRenderedComponent<AthleteStatStrip> RenderStrip(
        IReadOnlyList<AthleteParticipation> participations,
        int recordCount = 0) =>
        _context.Render<AthleteStatStrip>(parameters => parameters
            .Add(p => p.Participations, participations)
            .Add(p => p.RecordCount, recordCount));
}
