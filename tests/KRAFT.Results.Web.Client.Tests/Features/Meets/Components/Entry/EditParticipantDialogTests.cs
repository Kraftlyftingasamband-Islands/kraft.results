using System.Net;
using System.Net.Http.Json;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Components.Entry;

public sealed class EditParticipantDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;
    private UpdateParticipationCommand? _saved;
    private int _removeCount;

    public EditParticipantDialogTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task ShowsFieldsAndButtons_WhenOpened()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Assert
        cut.Find("h2").TextContent.ShouldBe("Breyta keppanda");
        cut.FindAll(".form-label").Select(l => l.TextContent.Trim()).ShouldBe(["Líkamsþyngd (kg)", "Félag", "Aldursflokkur"]);
        cut.FindAll("button").Select(b => b.TextContent.Trim()).ShouldBe(["Hætta við", "Vista", "Fjarlægja keppanda"]);
    }

    [Fact]
    public async Task PrefillsBodyWeightWithTwoDecimals_WhenOpened()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with { BodyWeight = 82.5m });

        // Assert
        BodyWeightInput(cut).GetAttribute("value").ShouldBe("82,50");
    }

    [Fact]
    public async Task OpensWithAnEmptyBodyWeight_WhenThereIsNone()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with { BodyWeight = null });

        // Assert
        BodyWeightInput(cut).GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Theory]
    [InlineData(",")]
    [InlineData(".")]
    public async Task KeepsTypedTextAndSaves_WhenTypingOneCharacterAtATime(string separator)
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        foreach (string typed in new[] { "8", "82", "82" + separator, "82" + separator + "5" })
        {
            await BodyWeightInput(cut).InputAsync(new ChangeEventArgs { Value = typed });
            BodyWeightInput(cut).GetAttribute("value").ShouldBe(typed);
        }

        await cut.Find("form").SubmitAsync();

        // Assert
        _saved.ShouldNotBeNull().BodyWeight.ShouldBe(82.5m);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task DisablesSave_WhenBodyWeightIsNotPositive(string text)
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        await BodyWeightInput(cut).InputAsync(new ChangeEventArgs { Value = text });

        // Assert
        cut.Find("button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task ListsEligibleAgeCategoriesWithLabels()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with
        {
            AgeCategorySlug = "junior",
            EligibleAgeCategorySlugs = ["subjunior", "junior", "open"],
        });

        // Assert
        cut.FindAll("#ed-age option").Select(o => o.TextContent).ShouldBe(["Drengjaflokkur", "Unglingaflokkur", "Opinn flokkur"]);
        cut.Find("#ed-age option[selected]").GetAttribute("value").ShouldBe("junior");
    }

    [Fact]
    public async Task ListsStoredAgeCategory_WhenLifterIsNoLongerEligible()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with
        {
            AgeCategorySlug = "junior",
            EligibleAgeCategorySlugs = ["open"],
        });

        // Assert
        cut.FindAll("#ed-age option").Select(o => o.GetAttribute("value")).ShouldBe(["junior", "open"]);
    }

    [Fact]
    public async Task SavesWithoutAgeCategory_WhenAgeCategoryIsUnchanged()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        _saved.ShouldNotBeNull().AgeCategorySlug.ShouldBeNull();
    }

    [Fact]
    public async Task SavesChosenAgeCategory_WhenAgeCategoryChanges()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with
        {
            EligibleAgeCategorySlugs = ["junior", "open"],
        });

        // Act
        await cut.Find("#ed-age").ChangeAsync(new ChangeEventArgs { Value = "junior" });
        await cut.Find("form").SubmitAsync();

        // Assert
        _saved.ShouldNotBeNull().AgeCategorySlug.ShouldBe("junior");
    }

    [Fact]
    public async Task ShowsClubAsTextWithLinkToAthletePage()
    {
        // Act
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with { ClubId = 7, Club = "Ármann" });

        // Assert
        cut.Find("#ed-club").TextContent.ShouldStartWith("Ármann · ");
        AngleSharp.Dom.IElement link = cut.Find("#ed-club a");
        link.TextContent.ShouldBe("Breyta á síðu keppanda");
        link.GetAttribute("href").ShouldBe("/athletes/jon-jonsson");
        cut.FindAll("select#ed-club").ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowsNoClub_WhenParticipationHasNoClub()
    {
        // Act
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Assert
        cut.Find("#ed-club").TextContent.ShouldStartWith("Ekkert félag · ");
    }

    [Fact]
    public async Task AsksForNoClubList_WhenOpened()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = _context.Render<EditParticipantDialog>(p => p
            .Add(c => c.Id, "ed")
            .Add(c => c.Participation, MakeParticipation())
            .Add(c => c.OnSave, EventCallback.Factory.Create<UpdateParticipationCommand>(this, command => _saved = command))
            .Add(c => c.OnRemove, EventCallback.Factory.Create(this, () => _removeCount++)));

        // Act
        await cut.InvokeAsync(() => cut.Instance.ShowAsync());

        // Assert
        _httpHandler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task HasNoClubField_AtInternationalMeet()
    {
        // Act
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with { ClubId = 7, Club = "Ármann" }, isInternational: true);

        // Assert
        cut.FindAll("#ed-club").ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowsClassMove_WhenBodyWeightChangesClass()
    {
        // Arrange
        _httpHandler.WeightCategory = "93";
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        await BodyWeightInput(cut).InputAsync(new ChangeEventArgs { Value = "90" });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".edit-dialog-move").TextContent.ShouldBe("Fer úr 83 kg í 93 kg flokk"));
        _httpHandler.Requests.ShouldContain("/meets/1/participations/1/weight-category?bodyWeight=90&ageCategorySlug=open");
    }

    [Fact]
    public async Task AsksForClassWithChosenAgeCategory_WhenAgeCategoryChanges()
    {
        // Arrange
        _httpHandler.WeightCategory = "74";
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with
        {
            EligibleAgeCategorySlugs = ["junior", "open"],
        });

        // Act
        await cut.Find("#ed-age").ChangeAsync(new ChangeEventArgs { Value = "junior" });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".edit-dialog-move").TextContent.ShouldBe("Fer úr 83 kg í 74 kg flokk"));
        _httpHandler.Requests.ShouldContain("/meets/1/participations/1/weight-category?bodyWeight=82.50&ageCategorySlug=junior");
    }

    [Fact]
    public async Task ShowsNoClassMove_WhenClassIsUnchanged()
    {
        // Arrange
        _httpHandler.WeightCategory = "83";
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        await BodyWeightInput(cut).InputAsync(new ChangeEventArgs { Value = "81" });

        // Assert
        await cut.WaitForAssertionAsync(() => _httpHandler.Requests.ShouldNotBeEmpty());
        cut.FindAll(".edit-dialog-move").ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowsMessageAndDisablesSave_WhenNoClassFits()
    {
        // Arrange
        _httpHandler.NoMatchingWeightCategory = true;
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        await BodyWeightInput(cut).InputAsync(new ChangeEventArgs { Value = "300" });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".edit-dialog-error").TextContent.ShouldBe("Enginn þyngdarflokkur passar við þessa líkamsþyngd."));
        cut.Find("button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task AsksForSecondClick_BeforeRemoving()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        await cut.Find(".edit-dialog-remove").ClickAsync(new());

        // Assert
        _removeCount.ShouldBe(0);
        cut.Find(".edit-dialog-remove").TextContent.Trim().ShouldBe("Fjarlægja Jón og allar lyftur?");
    }

    [Fact]
    public async Task Removes_OnSecondClick()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Act
        await cut.Find(".edit-dialog-remove").ClickAsync(new());
        await cut.Find(".edit-dialog-remove").ClickAsync(new());

        // Assert
        _removeCount.ShouldBe(1);
    }

    [Fact]
    public async Task DisablesAgeCategory_WhenOnlyOneIsOffered()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation());

        // Assert
        AngleSharp.Dom.IElement age = cut.Find("#ed-age");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
    }

    [Fact]
    public async Task KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Arrange
        IRenderedComponent<EditParticipantDialog> cut = await OpenAsync(MakeParticipation() with { EligibleAgeCategorySlugs = ["open", "masters1"] });

        // Assert
        AngleSharp.Dom.IElement age = cut.Find("#ed-age");
        age.HasAttribute("disabled").ShouldBeFalse();
        age.ClassList.ShouldNotContain("select-locked");
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _httpHandler.Dispose();
    }

    private static AngleSharp.Dom.IElement BodyWeightInput(IRenderedComponent<EditParticipantDialog> cut) => cut.Find("#ed-weight");

    private static MeetParticipation MakeParticipation() =>
        new(
            ParticipationId: 1,
            MeetId: 1,
            Rank: 1,
            Athlete: "Jón Jónsson",
            AthleteSlug: "jon-jonsson",
            Gender: "Karlar",
            YearOfBirth: 1990,
            AgeCategory: "Opinn flokkur",
            AgeCategorySlug: "open",
            WeightCategory: "83",
            Club: string.Empty,
            ClubSlug: string.Empty,
            ClubLogoImageFilename: null,
            Country: new ParticipationCountry("ISL", "IS", "Ísland"),
            BodyWeight: 82.5m,
            Total: 0m,
            IpfPoints: 0m,
            Disqualified: false,
            Attempts: [])
        {
            WeightCategoryMaxWeight = 83m,
            EligibleAgeCategorySlugs = ["open"],
        };

    private async Task<IRenderedComponent<EditParticipantDialog>> OpenAsync(MeetParticipation participation, bool isInternational = false)
    {
        IRenderedComponent<EditParticipantDialog> cut = _context.Render<EditParticipantDialog>(p => p
            .Add(c => c.Id, "ed")
            .Add(c => c.Participation, participation)
            .Add(c => c.IsInternational, isInternational)
            .Add(c => c.OnSave, EventCallback.Factory.Create<UpdateParticipationCommand>(this, command => _saved = command))
            .Add(c => c.OnRemove, EventCallback.Factory.Create(this, () => _removeCount++)));

        await cut.InvokeAsync(() => cut.Instance.ShowAsync());
        _httpHandler.Requests.Clear();
        return cut;
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public string WeightCategory { get; set; } = "83";

        public bool NoMatchingWeightCategory { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);

            if (NoMatchingWeightCategory)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new ErrorResponse("Meets.NoMatchingWeightCategory", "No matching weight category")),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new ParticipationWeightCategory(WeightCategory)),
            });
        }
    }
}
