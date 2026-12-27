using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Components;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetRegistrationsTests : IDisposable
{
    private const string ImageBaseUrl = "https://images.example/images";

    private static readonly ParticipationCountry Norway = new("NOR", "NO", "Noregur");

    private readonly BunitContext _context = new();

    public MeetRegistrationsTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ImageBaseUrl"] = ImageBaseUrl })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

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
    public void ShowsNameMetaAndBestResult_WithoutRankOrPoints()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR", bestResult: new(300m, null)),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        IElement row = cut.Find(".registration-list li");
        row.QuerySelectorAll("a.registration-name, .registration-meta, .registration-best").Length.ShouldBe(3);
        row.LastElementChild!.ClassList.ShouldContain("registration-best");
        cut.FindAll(".medal-badge").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsCurrentResultAsWeight_WithoutYear()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "83", bestResult: new(612.5m, null)),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        IElement best = cut.Find(".registration-best");
        best.TextContent.Trim().ShouldBe("612,5");
        best.ClassList.ShouldNotContain("registration-best--older");
        best.QuerySelectorAll("small").Length.ShouldBe(0);
    }

    [Fact]
    public void ShowsOlderResultMuted_WithYearUnderIt()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "83", bestResult: new(700m, 2024)),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        IElement best = cut.Find(".registration-best");
        best.ClassList.ShouldContain("registration-best--older");
        best.FirstChild!.TextContent.Trim().ShouldBe("700,0");
        best.QuerySelector("small")!.TextContent.ShouldBe("2024");
    }

    [Fact]
    public void ShowsExplanationAndDash_WhenSomeLifterHasResult()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "83", bestResult: new(612.5m, null)),
            MakeLifter(2, "Konur", "Opinn flokkur", "open", "63"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.Find(".registration-note").TextContent.ShouldBe("Besti árangur í þyngdarflokknum síðustu 12 mánuði fyrir mótið. Ártal fylgir eldri árangri.");
        IElement none = cut.FindAll(".registration-best--none").ShouldHaveSingleItem();
        none.TextContent.Trim().ShouldBe("–");
    }

    [Fact]
    public void ShowsNoExplanationOrDash_WhenNobodyHasResult()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "83"),
            MakeLifter(2, "Karlar", "Opinn flokkur", "open", "83"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.FindAll(".registration-note").Count.ShouldBe(0);
        cut.FindAll(".registration-best").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsResultAndFlag_WhenMeetIsInternational()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "93", country: Norway, bestResult: new(705m, null)),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters, isInternational: true);

        // Assert
        cut.Find(".registration-meta .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".registration-best").TextContent.Trim().ShouldBe("705,0");
    }

    [Fact]
    public void OrdersEachClass_ByCurrentThenOlderResultThenNone_TiesInIcelandicNameOrder()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Karlar", "Opinn flokkur", "open", "83", name: "Örn Ólafsson"),
            MakeLifter(2, "Karlar", "Opinn flokkur", "open", "83", name: "Sveinn Atlason", bestResult: new(700m, 2024)),
            MakeLifter(3, "Karlar", "Opinn flokkur", "open", "83", name: "Óskar Ólafsson", bestResult: new(612.5m, null)),
            MakeLifter(4, "Karlar", "Opinn flokkur", "open", "83", name: "Davíð Þórsson", bestResult: new(587.5m, null)),
            MakeLifter(5, "Karlar", "Opinn flokkur", "open", "83", name: "Ari Pálsson"),
            MakeLifter(6, "Karlar", "Opinn flokkur", "open", "83", name: "Oddur Jónsson", bestResult: new(612.5m, null)),
            MakeLifter(7, "Karlar", "Opinn flokkur", "open", "83", name: "Zóphonías Sveinsson", bestResult: new(500m, 2023)),
            MakeLifter(8, "Karlar", "Opinn flokkur", "open", "83", name: "Ásta Björk"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        cut.FindAll(".registration-name").Select(n => n.TextContent).ShouldBe(
        [
            "Oddur Jónsson",
            "Óskar Ólafsson",
            "Davíð Þórsson",
            "Sveinn Atlason",
            "Zóphonías Sveinsson",
            "Ari Pálsson",
            "Ásta Björk",
            "Örn Ólafsson",
        ]);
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

    [Fact]
    public void ShowsSmallClubLogoInFrontOfName_WithBirthYearAndClubStillUnderIt()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR", yearOfBirth: 1978, clubLogo: "kfr.png"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        IElement row = cut.Find(".registration-list li");
        row.FirstElementChild!.ClassList.ShouldContain("registration-logo");
        IElement logo = row.FirstElementChild.QuerySelector("img")!;
        logo.GetAttribute("src").ShouldBe($"{ImageBaseUrl}/kfr.png{LegacyImage.ClubLogoSmall}");
        logo.GetAttribute("alt").ShouldBe(string.Empty);
        cut.Find(".registration-meta").TextContent.Trim().ShouldBe("1978, KFR");
    }

    [Theory]
    [InlineData("KFR", null)]
    [InlineData("KFR", "")]
    [InlineData("", null)]
    public void ShowsEmptyLogoSlot_WhenThereIsNoLogo(string club, string? clubLogo)
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: club, clubLogo: clubLogo),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters);

        // Assert
        IElement slot = cut.Find(".registration-list li").FirstElementChild!;
        slot.ClassList.ShouldContain("registration-logo");
        slot.ChildElementCount.ShouldBe(0);
        slot.TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void ShowsNoLogoSlot_WhenMeetIsInternational()
    {
        // Arrange
        List<MeetRegisteredLifter> lifters =
        [
            MakeLifter(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR", country: Norway, clubLogo: "kfr.png"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(lifters, isInternational: true);

        // Assert
        cut.FindAll(".registration-logo").ShouldBeEmpty();
        cut.FindAll("img[src*=\"kfr.png\"]").ShouldBeEmpty();
        cut.FindAll(".registration-meta .country-flag").Count.ShouldBe(1);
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
        string? clubLogo = null,
        int yearOfBirth = 1990,
        ParticipationCountry? country = null,
        string? name = null,
        MeetRegisteredLifterBestResult? bestResult = null) =>
        new(
            Athlete: name ?? $"Lifter {id}",
            AthleteSlug: $"lifter-{id}",
            Gender: gender,
            YearOfBirth: yearOfBirth,
            AgeCategory: ageCategory,
            AgeCategorySlug: ageCategorySlug,
            WeightCategory: weightCategory,
            WeightCategoryMaxWeight: maxWeight,
            Club: club,
            ClubLogoImageFilename: clubLogo,
            Country: country ?? new ParticipationCountry("ISL", "IS", "Ísland"),
            BestResult: bestResult);

    private IRenderedComponent<MeetRegistrations> Render(List<MeetRegisteredLifter> lifters, bool isInternational = false) =>
        _context.Render<MeetRegistrations>(parameters => parameters
            .Add(p => p.Lifters, lifters)
            .Add(p => p.IsInternational, isInternational));
}
