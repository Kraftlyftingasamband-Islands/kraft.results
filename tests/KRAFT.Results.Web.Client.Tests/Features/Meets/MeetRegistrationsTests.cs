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
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Karlar", "Opinn flokkur", "open", "83"),
            MakeParticipation(2, "Konur", "Opinn flokkur", "open", "63"),
            MakeParticipation(3, "Karlar", "Unglingaflokkur", "junior", "93"),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations);

        // Assert
        cut.FindAll("h3").Select(h => h.TextContent).ShouldBe(
        [
            "Karlar — Unglingaflokkur",
            "Konur — Opinn flokkur",
            "Karlar — Opinn flokkur",
        ]);
    }

    [Fact]
    public void GroupsWeightClassesByBodyWeight_WithinAgeCategory()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Karlar", "Opinn flokkur", "open", "120+", bodyWeight: 130m),
            MakeParticipation(2, "Karlar", "Opinn flokkur", "open", "83", bodyWeight: 82m),
            MakeParticipation(3, "Karlar", "Opinn flokkur", "open", "83", bodyWeight: 80m),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations);

        // Assert
        cut.FindAll(".registration-class-label").Select(l => l.TextContent).ShouldBe(["83 kg", "120+ kg"]);
        cut.FindAll(".registration-class")[0].QuerySelectorAll(".registration-name").Length.ShouldBe(2);
    }

    [Fact]
    public void ShowsNameLinkBirthYearAndClub()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR", yearOfBirth: 1978),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations);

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
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Konur", "Opinn flokkur", "open", "57", club: string.Empty, yearOfBirth: 0),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations);

        // Assert
        cut.FindAll(".registration-meta").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsFlagBeforeBirthYear_AndNoClub_WhenMeetIsInternational()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Konur", "Opinn flokkur", "open", "57", club: "ISL", yearOfBirth: 1998, country: Norway),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations, isInternational: true);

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
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Konur", "Opinn flokkur", "open", "57", yearOfBirth: 0, country: Norway),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations, isInternational: true);

        // Assert
        cut.Find(".registration-meta .country-flag").GetAttribute("title").ShouldBe("Noregur");
        cut.Find(".registration-meta .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/no.svg");
        cut.FindAll(".registration-meta .country-flag-code").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoFlag_WhenMeetIsDomestic()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Konur", "Opinn flokkur", "open", "57", club: "KFR", country: Norway),
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations);

        // Assert
        cut.FindAll(".country-flag").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsNoAttemptsTotalRankOrPoints()
    {
        // Arrange
        List<MeetParticipation> participations =
        [
            MakeParticipation(1, "Konur", "Opinn flokkur", "open", "57") with
            {
                Total = 300m,
                IpfPoints = 70m,
                Attempts = [new MeetAttempt(KRAFT.Results.Contracts.Discipline.Squat, 1, 100m, true)],
            },
        ];

        // Act
        IRenderedComponent<MeetRegistrations> cut = Render(participations);

        // Assert
        cut.Markup.ShouldNotContain("100,0");
        cut.Markup.ShouldNotContain("300,0");
        cut.Markup.ShouldNotContain("70,00");
        cut.FindAll(".medal-badge").Count.ShouldBe(0);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetParticipation MakeParticipation(
        int id,
        string gender,
        string ageCategory,
        string ageCategorySlug,
        string weightCategory,
        decimal bodyWeight = 0m,
        string club = "",
        int yearOfBirth = 1990,
        ParticipationCountry? country = null) =>
        new(
            ParticipationId: id,
            MeetId: 1,
            Rank: 0,
            Athlete: $"Lifter {id}",
            AthleteSlug: $"lifter-{id}",
            Gender: gender,
            YearOfBirth: yearOfBirth,
            AgeCategory: ageCategory,
            AgeCategorySlug: ageCategorySlug,
            WeightCategory: weightCategory,
            Club: club,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: country ?? new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: bodyWeight,
            Total: 0m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: []);

    private IRenderedComponent<MeetRegistrations> Render(List<MeetParticipation> participations, bool isInternational = false) =>
        _context.Render<MeetRegistrations>(parameters => parameters
            .Add(p => p.Participations, participations)
            .Add(p => p.IsInternational, isInternational));
}
