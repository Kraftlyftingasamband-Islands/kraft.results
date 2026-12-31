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
        cut.Find("table.results-table td.col-country .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find("table.results-table td.col-country .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll("table.results-table td.col-country .country-flag-code").Count.ShouldBe(0);
        cut.Find("ul.results-list .line-club .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find("ul.results-list .line-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll("ul.results-list .line-club .country-flag-code").Count.ShouldBe(0);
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
        cut.Find("table.results-table td.col-country .country-flag").GetAttribute("title").ShouldBe("Ísland");
        cut.Find("table.results-table td.col-country .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/is.svg");
        cut.FindAll("table.results-table td.col-country .country-flag-code").Count.ShouldBe(0);
        cut.Find("ul.results-list .line-club .country-flag").GetAttribute("title").ShouldBe("Ísland");
        cut.Find("ul.results-list .line-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/is.svg");
        cut.FindAll("ul.results-list .line-club .country-flag-code").Count.ShouldBe(0);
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

    [Fact]
    public void OpenAndAgeClasses_ListsEveryoneInTheOpenClassByStoredPlace_ThenEachAgeClassByItsOwnPlace()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Bjarni", "Karlar", "open", "105", rank: 1, bodyWeight: 103m, ageCategoryPlace: 1),
            Make("Gunnar", "Karlar", "junior", "105", rank: 3, bodyWeight: 101m, ageCategoryPlace: 1),
            Make("Ásgeir", "Karlar", "open", "105", rank: 2, bodyWeight: 102m, ageCategoryPlace: 2),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isOpenAndAgeClasses: true);

        // Assert
        IElement[] groups = [.. cut.FindAll("section.results-group")];
        groups.Select(g => g.QuerySelector("h3")!.TextContent).ShouldBe(["Karlar — Opinn flokkur", "Karlar — junior"]);
        RankedNames(groups[0], "table.results-table tbody tr").ShouldBe(["1 Bjarni", "2 Ásgeir", "3 Gunnar"]);
        RankedNames(groups[1], "table.results-table tbody tr").ShouldBe(["1 Gunnar"]);
    }

    [Fact]
    public void OpenAndAgeClasses_RanksPhoneListLikeTheTable()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Bjarni", "Karlar", "open", "105", rank: 1, ageCategoryPlace: 1),
            Make("Gunnar", "Karlar", "junior", "105", rank: 2, ageCategoryPlace: 1),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isOpenAndAgeClasses: true);

        // Assert
        IElement[] groups = [.. cut.FindAll("section.results-group")];
        RankedNames(groups[0], "ul.results-list > li").ShouldBe(["1 Bjarni", "2 Gunnar"]);
        RankedNames(groups[1], "ul.results-list > li").ShouldBe(["1 Gunnar"]);
    }

    [Fact]
    public void OpenAndAgeClasses_ListsUnplacedLifterLastInAgeClass_WithDashRank()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Atli", "Karlar", "junior", "105", rank: 0, disqualified: true),
            Make("Gunnar", "Karlar", "junior", "105", rank: 3, ageCategoryPlace: 1),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isOpenAndAgeClasses: true);

        // Assert
        IElement juniors = cut.FindAll("section.results-group")[1];
        RankedNames(juniors, "table.results-table tbody tr").ShouldBe(["1 Gunnar", "– Atli"]);
    }

    [Fact]
    public void OpenAndAgeClasses_ShowsOpenClassPerGender_WhenNobodyIsRegisteredAsOpen()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Anna", "Konur", "junior", "63", ageCategoryPlace: 1),
            Make("Gunnar", "Karlar", "junior", "105", ageCategoryPlace: 1),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isOpenAndAgeClasses: true);

        // Assert
        cut.FindAll("section.results-group h3").Select(h => h.TextContent)
            .ShouldBe(["Konur — Opinn flokkur", "Karlar — Opinn flokkur", "Konur — junior", "Karlar — junior"]);
    }

    [Fact]
    public void OpenAndAgeClasses_ShowsOnlyTheOpenClass_WhenOpenClassIsSelected()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            Make("Bjarni", "Karlar", "open", "105", rank: 1, ageCategoryPlace: 1),
            Make("Gunnar", "Karlar", "junior", "105", rank: 2, ageCategoryPlace: 1),
        ];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isOpenAndAgeClasses: true, selectedAgeCategorySlug: "open");

        // Assert
        cut.FindAll("section.results-group h3").Select(h => h.TextContent).ShouldBe(["Karlar — Opinn flokkur"]);
        cut.FindAll("table.results-table .result-name").Select(n => n.TextContent).ShouldBe(["Bjarni", "Gunnar"]);
    }

    [Fact]
    public void OpenAndAgeClasses_ShowsOnlyTheSelectedAgeClass_WhenAnotherClassIsSelected()
    {
        // Arrange
        List<MeetParticipation> participations = [Make("Gunnar", "Karlar", "junior", "105", rank: 2, ageCategoryPlace: 1)];

        // Act
        IRenderedComponent<MeetResultsSection> cut = Render(participations, isOpenAndAgeClasses: true, selectedAgeCategorySlug: "junior");

        // Assert
        cut.FindAll("section.results-group h3").Select(h => h.TextContent).ShouldBe(["Karlar — junior"]);
        RankedNames(cut.Find("section.results-group"), "table.results-table tbody tr").ShouldBe(["1 Gunnar"]);
    }

    [Fact]
    public void OrdersWeightClassesByUpperLimit_WithAndWithoutBodyWeights()
    {
        // Arrange
        List<MeetParticipation> weighed =
        [
            Make("Dagur", "Karlar", "open", "120+", bodyWeight: 130m),
            Make("Bjarni", "Karlar", "open", "83", bodyWeight: 80m),
            Make("Cecil", "Karlar", "open", "105", bodyWeight: 101m),
            Make("Anna", "Karlar", "open", "74", bodyWeight: 70m),
        ];
        List<MeetParticipation> withheld = [.. weighed.Select(p => p with { BodyWeight = null })];

        // Act
        List<string> shown = Names(Render(weighed));
        List<string> hidden = Names(Render(withheld));

        // Assert
        shown.ShouldBe(["Anna", "Bjarni", "Cecil", "Dagur"]);
        hidden.ShouldBe(shown);

        static List<string> Names(IRenderedComponent<MeetResultsSection> cut) =>
            [.. cut.FindAll("table.results-table .result-name").Select(n => n.TextContent)];
    }

    public void Dispose() => _context.Dispose();

    private static List<string> RankedNames(IElement group, string rowSelector) =>
        group.QuerySelectorAll(rowSelector)
            .Select(row => $"{row.QuerySelector(".result-rank, .medal-badge")!.TextContent.Trim()} {row.QuerySelector(".result-name")!.TextContent}")
            .ToList();

    private static MeetParticipation Make(
        string name,
        string gender,
        string ageSlug,
        string weightClass,
        int rank = 1,
        decimal? bodyWeight = 82.5m,
        bool disqualified = false,
        string club = "",
        string clubSlug = "",
        ParticipationCountry? country = null,
        int? ageCategoryPlace = null) =>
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
            Attempts: [])
        {
            WeightCategoryMaxWeight = WeightClassLimit.For(weightClass),
            AgeCategoryPlace = ageCategoryPlace,
        };

    private IRenderedComponent<MeetResultsSection> Render(
        List<MeetParticipation> participations,
        Dictionary<Discipline, bool>? disciplines = null,
        bool isInternational = false,
        bool showClubs = true,
        bool showBodyWeight = true,
        bool isOpenAndAgeClasses = false,
        string? selectedAgeCategorySlug = null) =>
        _context.Render<MeetResultsSection>(parameters => parameters
            .Add(p => p.IsOpenAndAgeClasses, isOpenAndAgeClasses)
            .Add(p => p.SelectedAgeCategorySlug, selectedAgeCategorySlug)
            .Add(p => p.Participations, participations)
            .Add(p => p.IncludedDisciplines, disciplines ?? AllDisciplines)
            .Add(p => p.ShowIpfPoints, true)
            .Add(p => p.ShowClubs, showClubs)
            .Add(p => p.IsInternational, isInternational)
            .Add(p => p.ShowBodyWeight, showBodyWeight));
}
