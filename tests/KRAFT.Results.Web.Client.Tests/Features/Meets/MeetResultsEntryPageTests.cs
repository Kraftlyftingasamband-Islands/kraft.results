using System.Net;
using System.Reflection;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetResultsEntryPageTests : IDisposable
{
    private readonly BunitContext _context = new();

    [Fact]
    public void RequiresAdminRole()
    {
        // Arrange
        AuthorizeAttribute? attribute = typeof(MeetResultsEntryPage).GetCustomAttribute<AuthorizeAttribute>();

        // Act

        // Assert
        attribute.ShouldNotBeNull();
        attribute.Roles.ShouldBe("Admin");
    }

    [Fact]
    public void ShowsHeadingAndMeetTitleWithDate_WhenLoaded()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("h1").TextContent.ShouldBe("Skrá úrslit");
            cut.Find(".meet-line").TextContent.Trim().ShouldBe("Test Meet, 15.03.2024");
        });
    }

    [Fact]
    public void ShowsUnpublishedNotice_WhenMeetIsUnpublished()
    {
        // Arrange
        RegisterAdmin([], publishedResults: false);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
            cut.Find(".unpublished-notice").TextContent.Trim().ShouldBe("Úrslit eru ekki birt. Aðeins stjórnendur sjá þau."));
    }

    [Fact]
    public void HidesUnpublishedNotice_WhenMeetIsPublished()
    {
        // Arrange
        RegisterAdmin([]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".meet-line").ShouldNotBeNull());
        cut.FindAll(".unpublished-notice").Count.ShouldBe(0);
    }

    [Fact]
    public void ShowsBackLinkToMeetPage()
    {
        // Arrange
        RegisterAdmin([]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            IElement link = cut.Find("a.back-link");
            link.TextContent.ShouldBe("Til baka á mótssíðu");
            link.GetAttribute("href").ShouldBe("/meets/test-meet");
        });
    }

    [Fact]
    public void ShowsClubFieldAndRequestsClubOptions_WhenMeetIsDomestic()
    {
        // Arrange
        List<string> paths = RegisterAdmin([MakeParticipation(1, "Jón Jónsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".add-participant-form").ShouldNotBeNull());
        cut.FindAll("#team-input").Count.ShouldBe(1);
        paths.ShouldContain("/teams/options");
    }

    [Fact]
    public void HidesClubFieldAndSkipsClubOptions_WhenMeetIsInternational()
    {
        // Arrange
        List<string> paths = RegisterAdmin([MakeParticipation(1, "Jón Jónsson")], isInternational: true);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".add-participant-form").ShouldNotBeNull());
        cut.FindAll("#team-input").Count.ShouldBe(0);
        cut.Markup.ShouldNotContain("Félag");
        paths.ShouldNotContain("/teams/options");
    }

    [Fact]
    public void ShowsFlagAndLandHeader_WhenMeetIsInternationalAndNoLifterHasClub()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")], isInternational: true);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".p-club .country-flag").GetAttribute("title").ShouldBe("Ísland");
            cut.Find(".p-club .country-flag img.country-flag-image").GetAttribute("src").ShouldBe("/images/flags/is.svg");
            cut.FindAll(".p-club .country-flag-code").Count.ShouldBe(0);
            cut.Find(".card-col-headers").TextContent.ShouldContain("Land");
        });
    }

    [Fact]
    public void ShowsNoFlagAndFelagHeader_WhenMeetIsDomestic()
    {
        // Arrange
        MeetParticipation participation = MakeParticipation(1, "Jón Jónsson") with
        {
            Club = "Ármann",
            ClubSlug = "armann",
        };
        RegisterAdmin([participation]);
        RegisterConfiguration();

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".p-card").Count.ShouldBe(1));
        cut.FindAll(".country-flag").Count.ShouldBe(0);
        cut.Find(".card-col-headers .col-header-center").TextContent.Trim().ShouldBe("Félag");
        cut.Find("a.p-club").GetAttribute("href").ShouldBe("/teams/armann");
    }

    [Fact]
    public void ShowsOnlyAddParticipantForm_WhenMeetHasNoParticipants()
    {
        // Arrange
        RegisterAdmin([]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".add-participant-form").ShouldNotBeNull();
            cut.FindAll(".p-card").Count.ShouldBe(0);
        });
    }

    [Fact]
    public void ShowsOneEditButtonAndNoRemoveButton_ForEachLifter()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson"), MakeParticipation(2, "Gunnar Gunnarsson")]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll("button.btn-edit-participant").Select(b => b.TextContent).ShouldBe(["Breyta", "Breyta"]);
            cut.FindAll("button.btn-remove-participant").ShouldBeEmpty();
            cut.FindAll("button.btn-edit-weight").ShouldBeEmpty();
        });
    }

    [Fact]
    public void ShowsAndEditsBodyWeight_WhenMeetHidesBodyWeight()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson")], showBodyWeight: false);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".p-meta").TextContent.ShouldContain("1990 · 82,50 kg");
            cut.FindAll("button.btn-edit-participant").Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task ShowsInlineAttemptInput_WhenAttemptPillClicked()
    {
        // Arrange
        RegisterAdmin([MakeParticipation(1, "Jón Jónsson", attempts: [new MeetAttempt(Discipline.Squat, 1, 200m, true)])]);
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.FindAll("button.pill-clickable").Count.ShouldBeGreaterThan(0));

        // Act
        IElement pill = cut.FindAll("button.pill-clickable")[0];
        await cut.InvokeAsync(() => pill.Click());

        // Assert
        cut.Find("input.inline-attempt-input").GetAttribute("value").ShouldBe("200,0");
    }

    [Fact]
    public void GroupsLiftersByAgeCategoryAndGenderThenWeightClass_InMeetPageOrder()
    {
        // Arrange
        RegisterAdmin(
        [
            MakeParticipation(1, "Opin Kona", gender: "F", ageCategory: "Open", ageCategorySlug: "open", weightCategory: "63", bodyWeight: 62m),
            MakeParticipation(2, "Opinn Þungur", gender: "M", ageCategory: "Open", ageCategorySlug: "open", weightCategory: "93", bodyWeight: 92m),
            MakeParticipation(3, "Opinn Léttur", gender: "M", ageCategory: "Open", ageCategorySlug: "open", weightCategory: "83", bodyWeight: 82m),
            MakeParticipation(4, "Ungur Maður", gender: "M", ageCategory: "Junior", ageCategorySlug: "junior", weightCategory: "74", bodyWeight: 73m),
        ]);

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".card-section h3").Select(h => h.TextContent).ShouldBe(
                ["M — Junior", "M — Open", "F — Open"]);
            cut.FindAll(".card-section h4").Select(h => h.TextContent).ShouldBe(
                ["74 kg", "83 kg", "93 kg", "63 kg"]);
            cut.FindAll(".p-name").Select(n => n.TextContent).ShouldBe(
                ["Ungur Maður", "Opinn Léttur", "Opinn Þungur", "Opin Kona"]);
        });
    }

    [Fact]
    public void ListsEachLifterOnceInTheirOwnAgeCategory_AtMeetWithOpenAndAgeClasses()
    {
        // Arrange
        RegisterAdmin(
        [
            MakeParticipation(1, "Opinn Maður", ageCategory: "Open", ageCategorySlug: "open"),
            MakeParticipation(2, "Ungur Maður", ageCategory: "Junior", ageCategorySlug: "junior"),
        ],
        resultMode: "AgeCategoriesAndOpen");

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".card-section h3").Select(h => h.TextContent).ShouldBe(["M — Junior", "M — Open"]);
            cut.FindAll(".p-name").Select(n => n.TextContent).ShouldBe(["Ungur Maður", "Opinn Maður"]);
        });
    }

    [Fact]
    public void ShowsNotFoundMessage_WhenMeetReturnsNull()
    {
        // Arrange
        RegisterNullMeetHttpClient();

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("[role='alert']").TextContent.ShouldContain("fannst ekki");
        });
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static MeetParticipation MakeParticipation(
        int participationId,
        string athlete,
        string gender = "M",
        string ageCategory = "Open",
        string ageCategorySlug = "open",
        string weightCategory = "83",
        decimal bodyWeight = 82.5m,
        IEnumerable<MeetAttempt>? attempts = null) =>
        new(
            ParticipationId: participationId,
            MeetId: 1,
            Rank: participationId,
            Athlete: athlete,
            AthleteSlug: $"athlete-{participationId}",
            Gender: gender,
            YearOfBirth: 1990,
            AgeCategory: ageCategory,
            AgeCategorySlug: ageCategorySlug,
            WeightCategory: weightCategory,
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: bodyWeight,
            Total: 0m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: attempts ?? []);

    private IRenderedComponent<MeetResultsEntryPage> RenderPage() =>
        _context.Render<MeetResultsEntryPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    private void RegisterConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageBaseUrl"] = "https://images.example.com",
            })
            .Build();
        _context.Services.AddSingleton(configuration);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private void RegisterNullMeetHttpClient()
    {
        NullMeetHandler handler = new();
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization().SetRoles("Admin");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private List<string> RegisterAdmin(
        List<MeetParticipation> participations,
        bool publishedResults = true,
        bool isInternational = false,
        bool showBodyWeight = true,
        string resultMode = "Standard")
    {
        List<string> requestedPaths = [];
        MeetDetailsPageMockHandler mock = new(participations, publishedResults: publishedResults, isInternational: isInternational, showBodyWeight: showBodyWeight, resultMode: resultMode);
        RecordingHandler handler = new(mock, requestedPaths);
        HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.AddAuthorization().SetRoles("Admin");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        return requestedPaths;
    }

    private sealed class RecordingHandler(HttpMessageHandler inner, List<string> paths) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            paths.Add(request.RequestUri?.AbsolutePath ?? string.Empty);
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class NullMeetHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
