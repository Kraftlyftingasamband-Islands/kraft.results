using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Results;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetResultsSectionTests : IDisposable
{
    private static readonly Dictionary<Discipline, bool> AllDisciplines = new()
    {
        [Discipline.Squat] = true,
        [Discipline.Bench] = true,
        [Discipline.Deadlift] = true,
    };

    private readonly BunitContext _context = new();

    [Fact]
    public void RendersOneTablePerGenderAndAgeCategory()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("A", "Karlar", "open", "83"),
            Make("B", "Konur", "open", "63"),
            Make("C", "Karlar", "junior", "83"),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations);

        // Assert
        cut.FindAll("h3").Count.ShouldBe(3);
        cut.FindAll("table.results-table").Count.ShouldBe(3);
    }

    [Fact]
    public void SpansClassHeaderAcrossItsLifters_AndOrdersClassesByWeight()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("A", "Karlar", "open", "83+", rank: 1, bodyWeight: 100m),
            Make("B", "Karlar", "open", "83", rank: 1, bodyWeight: 80m),
            Make("C", "Karlar", "open", "83", rank: 2, bodyWeight: 82m),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations);

        // Assert
        IElement[] headers = [.. cut.FindAll("table.results-table th[scope='rowgroup']")];
        headers.Select(h => h.TextContent.Trim()).ShouldBe(["83 kg", "83+ kg"]);
        headers.Select(h => h.GetAttribute("rowspan")).ShouldBe(["2", "1"]);
        cut.FindAll("table.results-table tbody").Count.ShouldBe(2);
    }

    [Fact]
    public void ListsDisqualifiedLiftersLast_WithDashRankAndTag()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Anna", "Karlar", "open", "83", rank: 1, disqualified: true),
            Make("Bjarni", "Karlar", "open", "83", rank: 2),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations);

        // Assert
        IElement[] rows = [.. cut.FindAll("table.results-table tbody tr")];
        rows[0].QuerySelector(".result-name")!.TextContent.ShouldBe("Bjarni");
        rows[1].QuerySelector(".result-name")!.TextContent.ShouldBe("Anna");
        rows[1].QuerySelector(".result-dq")!.TextContent.ShouldBe("Úr leik");
        rows[1].QuerySelector(".result-rank")!.TextContent.ShouldBe("–");
    }

    [Fact]
    public void ShowsDashRank_WhenRankIsIntMaxValue()
    {
        // Arrange
        List<MeetParticipation> participations = [Make("Anna", "Karlar", "open", "83", rank: int.MaxValue)];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations);

        // Assert
        cut.Find("table.results-table .result-rank").TextContent.ShouldBe("–");
    }

    [Fact]
    public void ShowsOnlyIncludedLiftColumns()
    {
        // Arrange
        List<MeetParticipation> participations = [Make("Anna", "Karlar", "open", "83")];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(
            participations,
            new Dictionary<Discipline, bool> { [Discipline.Bench] = true });

        // Assert
        string[] headers = [.. cut.FindAll("table.results-table thead th").Select(h => h.TextContent.Trim())];
        headers.ShouldBe(["Flokkur", string.Empty, "Nafn", "Félag", Discipline.Bench.ToDisplayName(), Constants.Total, "IPF stig"]);
    }

    [Fact]
    public void LinksClubToItsPage_AndRendersPlainTextWithoutSlug()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Anna", "Karlar", "open", "83", rank: 1, club: "ÁRM", clubSlug: "armann"),
            Make("Bjarni", "Karlar", "open", "83", rank: 2, club: "KFR", clubSlug: string.Empty),
            Make("Cecil", "Karlar", "open", "83", rank: 3),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations);

        // Assert
        IElement[] cells = [.. cut.FindAll("table.results-table td.col-club")];
        cells[0].QuerySelector("a")!.GetAttribute("href").ShouldBe("/teams/armann");
        cells[1].QuerySelector("a").ShouldBeNull();
        cells[1].TextContent.Trim().ShouldBe("KFR");
        cells[2].TextContent.Trim().ShouldBe(string.Empty);
    }

    [Fact]
    public void RendersPhoneListWithClassLabelOnlyOnFirstLifterOfEachClass()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Anna", "Karlar", "open", "83", rank: 1, bodyWeight: 80m),
            Make("Bjarni", "Karlar", "open", "83", rank: 2, bodyWeight: 81m),
            Make("Cecil", "Karlar", "open", "93", rank: 1, bodyWeight: 90m),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations);

        // Assert
        cut.FindAll("ul.results-list > li").Count.ShouldBe(3);
        cut.FindAll("ul.results-list .class-label").Select(l => l.TextContent.Trim()).ShouldBe(["83 kg", "93 kg"]);
        cut.FindAll("ul.results-list > li")[0].QuerySelectorAll(".line-attempts .pill").Length.ShouldBe(9);
    }

    [Fact]
    public void ShowsCountryInPlaceOfClub_InTableAndPhoneList_WhenInternational()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Kari", "Konur", "open", "63", club: "ISL", clubSlug: "iceland", country: new ParticipationCountry("NOR", "NO", "Noregur")),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isInternational: true);

        // Assert
        string[] headers = [.. cut.FindAll("table.results-table thead th").Select(h => h.TextContent.Trim())];
        headers.ShouldBe(["Flokkur", string.Empty, "Nafn", "Land", Discipline.Squat.ToDisplayName(), Discipline.Bench.ToDisplayName(), Discipline.Deadlift.ToDisplayName(), Constants.Total, "IPF stig"]);
        cut.Find("table.results-table td.col-country .country-flag-code").TextContent.ShouldBe("NOR");
        cut.Find("ul.results-list .line-club .country-flag-code").TextContent.ShouldBe("NOR");
        cut.FindAll(".result-club").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsCountry_WhenInternationalAndNoLifterHasAClub()
    {
        // Arrange
        List<MeetParticipation> participations = [Make("Kari", "Konur", "open", "63")];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isInternational: true, showClubs: false);

        // Assert
        cut.Find("table.results-table td.col-country .country-flag-code").TextContent.ShouldBe("ISL");
        cut.Find("ul.results-list .line-club .country-flag-code").TextContent.ShouldBe("ISL");
    }

    [Fact]
    public void ShowsNoClubOrCountryColumn_WhenDomesticAndNoLifterHasAClub()
    {
        // Arrange
        List<MeetParticipation> participations = [Make("Anna", "Karlar", "open", "83")];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, showClubs: false);

        // Assert
        cut.FindAll("table.results-table td.col-club, table.results-table td.col-country").Count.ShouldBe(0);
        cut.FindAll(".country-flag").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsOnlyYearOfBirthUnderName_InTableAndPhoneList_WhenBodyWeightIsHidden()
    {
        // Arrange
        List<MeetParticipation> participations = [Make("Anna", "Karlar", "open", "90", bodyWeight: 90m)];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, showBodyWeight: false);

        // Assert
        cut.Find("table.results-table .result-meta").TextContent.ShouldBe("1990");
        cut.Find("ul.results-list .result-meta").TextContent.ShouldBe("1990");
    }

    [Fact]
    public void ShowsYearOfBirthAndBodyWeightUnderName_InTableAndPhoneList_WhenBodyWeightIsShown()
    {
        // Arrange
        List<MeetParticipation> participations = [Make("Anna", "Karlar", "open", "90", bodyWeight: 89.5m)];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations);

        // Assert
        cut.Find("table.results-table .result-meta").TextContent.ShouldBe("1990 · 89,50 kg");
        cut.Find("ul.results-list .result-meta").TextContent.ShouldBe("1990 · 89,50 kg");
    }

    public void Dispose() => _context.Dispose();

    private static MeetParticipation Make(
        string name,
        string gender,
        string ageSlug,
        string weightClass,
        int rank = 1,
        decimal bodyWeight = 82.5m,
        bool disqualified = false,
        string club = "",
        string clubSlug = "",
        ParticipationCountry? country = null) =>
        new(
            ParticipationId: 1,
            MeetId: 1,
            Rank: rank,
            Athlete: name,
            AthleteSlug: name.ToLowerInvariant(),
            Gender: gender,
            YearOfBirth: 1990,
            AgeCategory: ageSlug,
            AgeCategorySlug: ageSlug,
            WeightCategory: weightClass,
            Club: club,
            ClubSlug: clubSlug,
            ClubLogoImageFilename: null,
            Country: country ?? new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: bodyWeight,
            Total: 600m,
            IpfPoints: 80m,
            Disqualified: disqualified,
            Attempts: []);

    private IRenderedComponent<MeetResultsSection> Render(
        List<MeetParticipation> participations,
        Dictionary<Discipline, bool>? disciplines = null,
        bool isInternational = false,
        bool showClubs = true,
        bool showBodyWeight = true) =>
        _context.Render<MeetResultsSection>(parameters => parameters
            .Add(p => p.Participations, participations)
            .Add(p => p.IncludedDisciplines, disciplines ?? AllDisciplines)
            .Add(p => p.ShowIpfPoints, true)
            .Add(p => p.ShowClubs, showClubs)
            .Add(p => p.IsInternational, isInternational)
            .Add(p => p.ShowBodyWeight, showBodyWeight));
}
