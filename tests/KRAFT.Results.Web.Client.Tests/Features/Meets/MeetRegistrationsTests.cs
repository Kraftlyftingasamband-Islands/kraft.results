using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetRegistrationsTests : IDisposable
{
    private static readonly ParticipationCountry Norway = new("NOR", "NO", "Noregur");

    private readonly BunitContext _context = new();

    [Fact]
    public void GroupsByGenderAndAgeCategory_InResultsOrder()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "83"),
            MakeLifter(2, "Konur", "Opinn flokkur", "open", "63"),
            MakeLifter(3, "Karlar", "Unglingaflokkur", "junior", "93"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.FindAll("h3").Select(h => h.TextContent).ShouldBe(
        [
            "Karlar — Unglingaflokkur",
            "Konur — Opinn flokkur",
            "Karlar — Opinn flokkur",
        ]);
    }

    [Fact]
    public void OrdersWeightClassesByTheirUpperLimit_WithinAgeCategory()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "120+", maxWeight: 999m),
            MakeLifter(2, "Karlar", "Opinn flokkur", "open", "83", maxWeight: 83m),
            MakeLifter(3, "Karlar", "Opinn flokkur", "open", "83", maxWeight: 83m),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.FindAll(".registration-class-label").Select(l => l.TextContent).ShouldBe(["83 kg", "120+ kg"]);
        cut.FindAll(".registration-class")[0].QuerySelectorAll(".registration-name").Length.ShouldBe(2);
    }

    [Fact]
    public void ShowsNameLinkBirthYearAndClub()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR", yearOfBirth: 1978),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        IElement name = cut.Find(".registration-name");
        name.TextContent.ShouldBe("Lifter 1");
        name.GetAttribute("href").ShouldBe("/athletes/lifter-1");
        cut.Find(".registration-meta").TextContent.Trim().ShouldBe("1978, KFR");
    }

    [Fact]
    public void LeavesOutClubAndBirthYear_WhenUnknown()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: string.Empty, yearOfBirth: 0),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.FindAll(".registration-meta").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsFlagBeforeBirthYear_AndNoClub_WhenMeetIsInternational()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: "ISL", yearOfBirth: 1998, country: Norway),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters, isInternational: true);

        // Assert
        IElement meta = cut.Find(".registration-meta");
        meta.FirstElementChild!.ClassList.ShouldContain("country-flag");
        meta.QuerySelector(".country-flag")!.GetAttribute("title").ShouldBe("Noregur");
        meta.QuerySelectorAll(".country-flag-code").Length.ShouldBe(0);
        meta.TextContent.ShouldNotContain("ISL");
        meta.TextContent.Trim().ShouldEndWith("1998");
    }

    [Fact]
    public void ShowsFlag_WhenMeetIsInternationalAndBirthYearIsUnknown()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", yearOfBirth: 0, country: Norway),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters, isInternational: true);

        // Assert
        cut.Find(".registration-meta .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".registration-meta .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".registration-meta .country-flag-code").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoFlag_WhenMeetIsDomestic()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR", country: Norway),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.FindAll(".country-flag").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsOnlyNameAndMeta_WithoutRankOrPoints()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.Find(".registration-list li").Children.Select(c => c.ClassName).ShouldBe(["registration-name", "registration-meta"]);
        cut.FindAll(".medal-badge").Count.ShouldBe(0);
    }

    [Fact]
    public void LeavesOutLifterWithoutAgeCategory()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57"),
            MakeLifter(2, "Konur", string.Empty, string.Empty, "57"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.FindAll(".registration-name").ShouldHaveSingleItem().TextContent.ShouldBe("Lifter 1");
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetRegisteredLifter MakeLifter(
        int id,
        string gender,
        string ageCategory,
        string ageCategorySlug,
        string weightCategory,
        decimal maxWeight = 0m,
        string club = "",
        int yearOfBirth = 1990,
        ParticipationCountry? country = null) =>
        new(
            Athlete: $"Lifter {id}",
            AthleteSlug: $"lifter-{id}",
            Gender: gender,
            YearOfBirth: yearOfBirth,
            AgeCategory: ageCategory,
            AgeCategorySlug: ageCategorySlug,
            WeightCategory: weightCategory,
            WeightCategoryMaxWeight: maxWeight,
            Club: club,
            Country: country ?? new ParticipationCountry("ISL", "IS", "Ísland"));

    private IRenderedComponent<MeetRegistrations> Render(List<MeetRegisteredLifter> lifters, bool isInternational = false) =>
        _context.Render<MeetRegistrations>(parameters => parameters
            .Add(p => p.Lifters, lifters)
            .Add(p => p.IsInternational, isInternational));
}
