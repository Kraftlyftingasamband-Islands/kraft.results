using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Components;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class LinkPreviewTests
{
    private const string ImageBaseUrl = "https://images.example/images";

    private static readonly Uri BaseUri = new("https://results.example/");

    [Fact]
    public void Meet_DescribesDateAndPlace()
    {
        // Arrange
        MeetDetails meet = Meet(location: "Reykjavík");

        // Act
        LinkPreview? preview = LinkPreview.ForMeet(meet, BaseUri);

        // Assert
        preview.ShouldNotBeNull();
        preview.Title.ShouldBe("Íslandsmeistaramót");
        preview.Description.ShouldBe("15.03.2025, Reykjavík");
    }

    [Fact]
    public void Meet_DescribesOnlyTheDate_WhenLocationIsBlank()
    {
        // Arrange
        MeetDetails meet = Meet(location: " ");

        // Act
        LinkPreview? preview = LinkPreview.ForMeet(meet, BaseUri);

        // Assert
        preview.ShouldNotBeNull();
        preview.Description.ShouldBe("15.03.2025");
    }

    [Fact]
    public void Meet_DescribesBothDates_WhenItLastsSeveralDays()
    {
        // Arrange
        MeetDetails meet = Meet(location: "Akureyri", endDate: new DateOnly(2025, 3, 16));

        // Act
        LinkPreview? preview = LinkPreview.ForMeet(meet, BaseUri);

        // Assert
        preview.ShouldNotBeNull();
        preview.Description.ShouldBe("15.03.2025 - 16.03.2025, Akureyri");
    }

    [Fact]
    public void Meet_LinksToItsPageAndShowsTheSiteLogo()
    {
        // Arrange
        MeetDetails meet = Meet(location: "Reykjavík");

        // Act
        LinkPreview? preview = LinkPreview.ForMeet(meet, BaseUri);

        // Assert
        preview.ShouldNotBeNull();
        preview.Url.AbsoluteUri.ShouldBe("https://results.example/meets/islandsmeistaramot-2025");
        preview.Image.AbsoluteUri.ShouldBe("https://results.example/images/kraft-logo.png");
    }

    [Fact]
    public void Meet_HasNoPreview_WhenResultsAreUnpublished()
    {
        // Arrange
        MeetDetails meet = Meet(location: "Reykjavík", publishedResults: false);

        // Act
        LinkPreview? preview = LinkPreview.ForMeet(meet, BaseUri);

        // Assert
        preview.ShouldBeNull();
    }

    [Fact]
    public void Athlete_DescribesTheClub()
    {
        // Arrange
        AthleteDetails athlete = Athlete(club: "Breiðablik", photo: null);

        // Act
        LinkPreview preview = LinkPreview.ForAthlete(athlete, BaseUri, ImageBaseUrl);

        // Assert
        preview.Title.ShouldBe("Jón Jónsson");
        preview.Description.ShouldBe("Keppandi í kraftlyftingum, Breiðablik.");
        preview.Url.AbsoluteUri.ShouldBe("https://results.example/athletes/jon-jonsson");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Athlete_DescribesNoClub_WhenClubIsBlank(string? club)
    {
        // Arrange
        AthleteDetails athlete = Athlete(club: club, photo: null);

        // Act
        LinkPreview preview = LinkPreview.ForAthlete(athlete, BaseUri, ImageBaseUrl);

        // Assert
        preview.Description.ShouldBe("Keppandi í kraftlyftingum.");
    }

    [Fact]
    public void Athlete_ShowsTheLargePhoto()
    {
        // Arrange
        AthleteDetails athlete = Athlete(club: null, photo: "jon.jpg");

        // Act
        LinkPreview preview = LinkPreview.ForAthlete(athlete, BaseUri, ImageBaseUrl);

        // Assert
        preview.Image.AbsoluteUri.ShouldBe("https://images.example/images/jon.jpg?width=300&height=200&crop=auto");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../jon.jpg")]
    [InlineData("jon jon.jpg")]
    public void Athlete_ShowsTheSiteLogo_WhenThePhotoCannotBeServed(string? photo)
    {
        // Arrange
        AthleteDetails athlete = Athlete(club: null, photo: photo);

        // Act
        LinkPreview preview = LinkPreview.ForAthlete(athlete, BaseUri, ImageBaseUrl);

        // Assert
        preview.Image.AbsoluteUri.ShouldBe("https://results.example/images/kraft-logo.png");
    }

    [Fact]
    public void Club_IsNamedAndDescribedByItsFullTitle()
    {
        // Arrange
        ClubDetails club = Club(logo: null);

        // Act
        LinkPreview preview = LinkPreview.ForClub(club, year: null, BaseUri, ImageBaseUrl);

        // Assert
        preview.Title.ShouldBe("Kraftlyftingafélag Reykjavíkur");
        preview.Description.ShouldBe("Kraftlyftingafélag Reykjavíkur");
        preview.Url.AbsoluteUri.ShouldBe("https://results.example/teams/krafr");
    }

    [Fact]
    public void Club_LinksToTheSeasonPage_WhenAYearIsChosen()
    {
        // Arrange
        ClubDetails club = Club(logo: null);

        // Act
        LinkPreview preview = LinkPreview.ForClub(club, year: 2024, BaseUri, ImageBaseUrl);

        // Assert
        preview.Url.AbsoluteUri.ShouldBe("https://results.example/teams/krafr/2024");
    }

    [Fact]
    public void Club_ShowsTheLargeLogo()
    {
        // Arrange
        ClubDetails club = Club(logo: "krafr.png");

        // Act
        LinkPreview preview = LinkPreview.ForClub(club, year: null, BaseUri, ImageBaseUrl);

        // Assert
        preview.Image.AbsoluteUri.ShouldBe("https://images.example/images/krafr.png?width=128&height=128");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("krafr.png?x=1")]
    public void Club_ShowsTheSiteLogo_WhenTheLogoCannotBeServed(string? logo)
    {
        // Arrange
        ClubDetails club = Club(logo: logo);

        // Act
        LinkPreview preview = LinkPreview.ForClub(club, year: null, BaseUri, ImageBaseUrl);

        // Assert
        preview.Image.AbsoluteUri.ShouldBe("https://results.example/images/kraft-logo.png");
    }

    private static MeetDetails Meet(string location, DateOnly? endDate = null, bool publishedResults = true) =>
        new(
            MeetId: 1,
            Title: "Íslandsmeistaramót",
            Slug: "islandsmeistaramot-2025",
            Location: location,
            Text: string.Empty,
            StartDate: new DateOnly(2025, 3, 15),
            EndDate: endDate,
            Type: "Powerlifting",
            MeetTypeId: 1,
            ResultMode: "Standard",
            CalculatePlaces: true,
            IsInTeamCompetition: false,
            ShowBodyWeight: true,
            PublishedInCalendar: true,
            PublishedResults: publishedResults,
            RecordsPossible: false,
            IsClassic: true,
            ShowTeamPoints: false,
            Disciplines: [Discipline.Squat, Discipline.Bench, Discipline.Deadlift],
            PhotoCount: 0,
            IsUpcoming: false,
            IsInternational: false,
            RegistrationOpensOn: null,
            IsChampionship: false,
            AgeGroups: MeetAgeGroups.None,
            IsRegistrationOpen: false,
            ShowsRegistrations: false,
            IsOngoing: false);

    private static AthleteDetails Athlete(string? club, string? photo) =>
        new(
            Slug: "jon-jonsson",
            Name: "Jón Jónsson",
            YearOfBirth: 1990,
            Club: club,
            ClubSlug: null,
            ClubShortTitle: null,
            ClubLogoImageFilename: null,
            ProfileImageFilename: photo,
            AgeCategory: null,
            LatestWeightCategory: null);

    private static ClubDetails Club(string? logo) =>
        new(
            Slug: "krafr",
            Title: "KRAFR",
            ShortTitle: "KFR",
            FullTitle: "Kraftlyftingafélag Reykjavíkur",
            CountryCode: "ISL",
            LogoImageFilename: logo,
            ActiveFromYear: 2010,
            SeasonYears: [],
            Members: []);
}
