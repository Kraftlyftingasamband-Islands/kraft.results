using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class RegisterLifterDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;

    public RegisterLifterDialogTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task SetsAndDisablesAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        _httpHandler.Options = [Option("junior", "Unglingaflokkur")];

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        IElement age = cut.Find("#register-lifter-dialog-age");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.GetAttribute("value").ShouldBe("junior");
        age.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur"]);
        cut.Find("label[for=register-lifter-dialog-age]").TextContent.ShouldBe("Aldursflokkur");
    }

    [Fact]
    public async Task RegistersTheOnlyAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        _httpHandler.Options = [Option("junior", "Unglingaflokkur")];
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Act
        await cut.Find("#register-lifter-dialog-weight").ChangeAsync(new ChangeEventArgs { Value = "5" });
        await cut.Find("form").SubmitAsync();

        // Assert
        _httpHandler.Registered.ShouldNotBeNull().AgeCategorySlug.ShouldBe("junior");
    }

    [Fact]
    public async Task KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Arrange
        _httpHandler.Options = [Option("junior", "Unglingaflokkur"), Option("open", "Opinn flokkur")];

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        IElement age = cut.Find("#register-lifter-dialog-age");
        age.HasAttribute("disabled").ShouldBeFalse();
        age.ClassList.ShouldNotContain("select-locked");
        age.QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldBe(["junior", "open"]);
    }

    [Fact]
    public async Task KeepsTheDialogOpen_AfterRegistering_WithTheSavedMessage_AndAnEmptySearchInFocus()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        IElement saved = cut.Find(".nomination-dialog-saved");
        saved.GetAttribute("role").ShouldBe("status");
        saved.TextContent.ShouldBe("Skráning vistuð: Guðný Sýnisdóttir");
        cut.Find("#register-lifter-dialog-search").GetAttribute("value").ShouldBe(string.Empty);
        cut.FindAll("select").ShouldBeEmpty();
        cut.FindAll(".nomination-dialog-club").ShouldBeEmpty();
        _context.JSInterop.VerifyNotInvoke("Kraftresults.closeDialog");
        FocusedId().ShouldBe("register-lifter-dialog-search");
    }

    [Fact]
    public async Task RegistersTwoLiftersInARow()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        await cut.Find("form").SubmitAsync();

        // Act
        await ChooseAsync(cut, "Sigr", "sigrun");
        await cut.Find("form").SubmitAsync();

        // Assert
        _httpHandler.AllRegistered.Select(r => r.AthleteSlug).ShouldBe(["gudny-synisdottir", "sigrun"]);
        cut.Find(".nomination-dialog-saved").TextContent.ShouldBe("Skráning vistuð: Sigrún Prófsdóttir");
    }

    [Fact]
    public async Task KeepsTheSavedMessage_WhileTheNextLifterIsPicked()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        await cut.Find("form").SubmitAsync();

        // Act
        await ChooseAsync(cut, "Sigr", "sigrun");

        // Assert
        cut.Find(".nomination-dialog-saved").TextContent.ShouldBe("Skráning vistuð: Guðný Sýnisdóttir");
    }

    [Fact]
    public async Task ClearsTheSavedMessage_AndKeepsTheLifter_WhenTheNextRegistrationIsRefused()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        await cut.Find("form").SubmitAsync();
        await ChooseAsync(cut, "Sigr", "sigrun");
        _httpHandler.RefuseRegistration = true;

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        cut.FindAll(".nomination-dialog-saved").ShouldBeEmpty();
        cut.Find(".nomination-dialog-error").TextContent.ShouldBe("Er þegar skráður á mótið.");
        cut.Find("#register-lifter-dialog-search").GetAttribute("value").ShouldBe("Sigrún Prófsdóttir");
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe("5");
    }

    [Fact]
    public async Task UnticksTheBoardsExemption_ForTheNextLifter()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        _httpHandler.NeedsBoardExemption = true;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        await cut.Find(".nomination-dialog-exemption input").ChangeAsync(new ChangeEventArgs { Value = true });
        await cut.Find("form").SubmitAsync();

        // Act
        await ChooseAsync(cut, "Sigr", "sigrun");

        // Assert
        cut.Find(".nomination-dialog-exemption input").HasAttribute("checked").ShouldBeFalse();
        cut.Find("button[type=submit]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void CloseButton_ReadsLoka()
    {
        // Act
        IRenderedComponent<RegisterLifterDialog> cut = RenderDialog();

        // Assert
        cut.Find(".nomination-dialog-cancel").TextContent.ShouldBe("Loka");
    }

    [Fact]
    public async Task RegisterButton_IsMarkedBusy_WhileSaving()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        cut.Find("button[type=submit]").GetAttribute("aria-busy").ShouldBe("false");
        _httpHandler.HoldRegistration = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        Task submit = cut.Find("form").SubmitAsync();

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find("button[type=submit]").GetAttribute("aria-busy").ShouldBe("true"));
        _httpHandler.HoldRegistration.SetResult();
        await submit;
    }

    [Fact]
    public async Task HighlightsTheFirstMatch_WhenTheListArrives()
    {
        // Arrange
        IRenderedComponent<RegisterLifterDialog> cut = await ShowAsync();

        // Act
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Guð" });

        // Assert
        IElement search = cut.Find("#register-lifter-dialog-search");
        search.GetAttribute("role").ShouldBe("combobox");
        search.GetAttribute("type").ShouldBe("text");
        search.GetAttribute("aria-expanded").ShouldBe("true");
        search.GetAttribute("aria-controls").ShouldBe("register-lifter-dialog-results");
        search.GetAttribute("aria-activedescendant").ShouldBe("register-lifter-dialog-option-0");
        cut.Find("#register-lifter-dialog-results").GetAttribute("role").ShouldBe("listbox");
        cut.FindAll("[role=option]").Select(o => o.GetAttribute("aria-selected")).ShouldBe(["true", "false"]);
    }

    [Fact]
    public async Task ArrowKeysMoveTheHighlight_AndEnterPicksTheHighlightedLifter()
    {
        // Arrange
        IRenderedComponent<RegisterLifterDialog> cut = await ShowAsync();
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Guð" });

        // Act
        await KeyAsync(cut, "ArrowDown");
        await KeyAsync(cut, "ArrowDown");
        await KeyAsync(cut, "ArrowUp");
        await KeyAsync(cut, "ArrowDown");
        await KeyAsync(cut, "Enter");

        // Assert
        _httpHandler.Checked.ShouldBe(["sigrun"]);
        cut.Find("#register-lifter-dialog-search").GetAttribute("value").ShouldBe("Sigrún Prófsdóttir");
    }

    [Fact]
    public async Task Enter_DoesNothing_WhileTheAnswerToTheTextInTheBoxIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<RegisterLifterDialog> cut = await ShowAsync();
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Guð" });
        _httpHandler.HoldSearch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task typing = cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Guðn" });

        // Act
        await KeyAsync(cut, "Enter");

        // Assert
        _httpHandler.Checked.ShouldBeEmpty();
        _httpHandler.HoldSearch.SetResult();
        await typing;
    }

    [Fact]
    public async Task DropsTheCheck_OfALifterWhoIsNoLongerTheChosenOne()
    {
        // Arrange
        IRenderedComponent<RegisterLifterDialog> cut = await ShowAsync();
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Guð" });
        _httpHandler.HoldCheck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task picking = cut.Find(".nomination-dialog-result").ClickAsync(new());

        // Act
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Sig" });
        _httpHandler.HoldCheck.SetResult();
        await picking;

        // Assert
        cut.FindAll(".nomination-dialog-club").ShouldBeEmpty();
        cut.FindAll("select").ShouldBeEmpty();
        cut.Find("#register-lifter-dialog-search").GetAttribute("value").ShouldBe("Sig");
    }

    [Fact]
    public async Task Escape_ClosesTheOpenList_AndLeavesTheDialogOpen()
    {
        // Arrange
        IRenderedComponent<RegisterLifterDialog> cut = await ShowAsync();
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = "Guð" });

        // Act
        await KeyAsync(cut, "Escape");

        // Assert
        cut.FindAll("[role=option]").ShouldBeEmpty();
        cut.Find("#register-lifter-dialog-search").GetAttribute("aria-expanded").ShouldBe("false");
        cut.Find("#register-lifter-dialog-search").GetAttribute("value").ShouldBe("Guð");
        _context.JSInterop.VerifyNotInvoke("Kraftresults.closeDialog");
    }

    [Fact]
    public async Task FillsInTheSuggestedClass_AndPutsTheCursorOnRegister()
    {
        // Arrange
        _httpHandler.Suggested = 5;

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe("5");
        cut.FindAll(".form-hint").ShouldBeEmpty();
        cut.Find("button[type=submit]").HasAttribute("disabled").ShouldBeFalse();
        FocusedId().ShouldBe("register-lifter-dialog-register");
    }

    [Fact]
    public async Task HintsThereIsNoRecentResult_AndPutsTheCursorOnTheClass_WhenNothingIsSuggested()
    {
        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find(".form-hint").TextContent.ShouldBe("Engin nýleg úrslit, veldu þyngdarflokk");
        FocusedId().ShouldBe("register-lifter-dialog-weight");
    }

    [Fact]
    public async Task AsksForAClass_AndPutsTheCursorOnIt_WhenTheMeetDoesNotOfferTheSuggestedClass()
    {
        // Arrange
        _httpHandler.Suggested = 99;

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find(".form-hint").TextContent.ShouldBe("Veldu þyngdarflokk");
        FocusedId().ShouldBe("register-lifter-dialog-weight");
    }

    [Fact]
    public async Task RemovesTheHint_WhenAClassIsChosen()
    {
        // Arrange
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Act
        await cut.Find("#register-lifter-dialog-weight").ChangeAsync(new ChangeEventArgs { Value = "5" });

        // Assert
        cut.FindAll(".form-hint").ShouldBeEmpty();
    }

    [Fact]
    public async Task FillsInTheSuggestedClass_OnlyWhenThePreselectedAgeCategoryOffersIt()
    {
        // Arrange
        _httpHandler.Suggested = 6;
        _httpHandler.Options = [Option("open", "Opinn flokkur"), new("junior", "Unglingaflokkur", [new(6, "66")])];

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
        cut.Find(".form-hint").TextContent.ShouldBe("Veldu þyngdarflokk");
    }

    [Fact]
    public async Task DoesNotFillInAClearedClassAgain_WhenTheAgeCategoryIsChangedBack()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        _httpHandler.Options = [Option("open", "Opinn flokkur"), new("junior", "Unglingaflokkur", [new(6, "66")])];
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe("5");

        // Act
        await cut.Find("#register-lifter-dialog-age").ChangeAsync(new ChangeEventArgs { Value = "junior" });
        await cut.Find("#register-lifter-dialog-age").ChangeAsync(new ChangeEventArgs { Value = "open" });

        // Assert
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe(string.Empty);
    }

    [Fact]
    public async Task KeepsTheClass_WhenTheNewAgeCategoryOffersIt()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        _httpHandler.Options = [Option("open", "Opinn flokkur"), Option("junior", "Unglingaflokkur")];
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Act
        await cut.Find("#register-lifter-dialog-age").ChangeAsync(new ChangeEventArgs { Value = "junior" });

        // Assert
        cut.Find("#register-lifter-dialog-weight").GetAttribute("value").ShouldBe("5");
    }

    [Fact]
    public async Task PutsTheCursorOnTheExemption_WhenOnlyTheExemptionIsMissing()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        _httpHandler.NeedsBoardExemption = true;

        // Act
        await ChooseLifterAsync();

        // Assert
        FocusedId().ShouldBe("register-lifter-dialog-exemption");
    }

    [Fact]
    public async Task SelectsTheNameInTheSearch_WhenNoClassIsOffered()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        _httpHandler.Options = [];

        // Act
        await ChooseLifterAsync();

        // Assert
        _context.JSInterop.VerifyInvoke("Kraftresults.selectInput").Arguments.ShouldBe(["register-lifter-dialog-search"]);
        _context.JSInterop.VerifyNotInvoke("Kraftresults.focusElement");
    }

    [Fact]
    public async Task SelectsTheNameInTheSearch_WhenTheCheckFails()
    {
        // Arrange
        _httpHandler.FailCheck = true;

        // Act
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Assert
        cut.Find(".nomination-dialog-error").TextContent.ShouldBe("Villa kom upp. Reyndu aftur síðar.");
        _context.JSInterop.VerifyInvoke("Kraftresults.selectInput").Arguments.ShouldBe(["register-lifter-dialog-search"]);
    }

    [Fact]
    public async Task Submit_MovesTheCursorToTheExemption_AndSendsNothing_WhenOnlyTheExemptionIsMissing()
    {
        // Arrange
        _httpHandler.NeedsBoardExemption = true;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        await cut.Find("#register-lifter-dialog-weight").ChangeAsync(new ChangeEventArgs { Value = "5" });
        FocusedId().ShouldBe("register-lifter-dialog-weight");

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        FocusedId().ShouldBe("register-lifter-dialog-exemption");
        cut.Find("#register-lifter-dialog-exemption").HasAttribute("checked").ShouldBeFalse();
        _httpHandler.AllRegistered.ShouldBeEmpty();
    }

    [Fact]
    public async Task Submit_SendsNothing_AndLeavesTheCursor_WhenNoClassIsChosen()
    {
        // Arrange
        _httpHandler.NeedsBoardExemption = true;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        FocusedId().ShouldBe("register-lifter-dialog-weight");
        _httpHandler.AllRegistered.ShouldBeEmpty();
    }

    [Fact]
    public async Task SecondSubmit_WhileSaving_RegistersOnce()
    {
        // Arrange
        _httpHandler.Suggested = 5;
        IRenderedComponent<RegisterLifterDialog> cut = await ChooseLifterAsync();
        _httpHandler.HoldRegistration = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        Task first = cut.Find("form").SubmitAsync();
        Task second = cut.Find("form").SubmitAsync();
        _httpHandler.HoldRegistration.SetResult();
        await Task.WhenAll(first, second);

        // Assert
        _httpHandler.AllRegistered.Count.ShouldBe(1);
    }

    [Fact]
    public void SetsUpEnterInTheClassFields_Once()
    {
        // Act
        IRenderedComponent<RegisterLifterDialog> cut = RenderDialog();
        cut.Render();

        // Assert
        _context.JSInterop.VerifyInvoke("Kraftresults.setupEnterSubmit").Arguments.ShouldBe(["register-lifter-dialog"]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _httpHandler.Dispose();
    }

    private static NominationAgeCategoryOption Option(string slug, string title) =>
        new(slug, title, [new NominationWeightCategoryOption(5, "69")]);

    private static Task KeyAsync(IRenderedComponent<RegisterLifterDialog> cut, string key) =>
        cut.Find("#register-lifter-dialog-search").KeyDownAsync(new KeyboardEventArgs { Key = key });

    private static async Task ChooseAsync(IRenderedComponent<RegisterLifterDialog> cut, string query, string slug)
    {
        await cut.Find("#register-lifter-dialog-search").InputAsync(new ChangeEventArgs { Value = query });
        await cut.Find($".nomination-dialog-result[data-slug={slug}]").ClickAsync(new());
    }

    // The id of the element the dialog put the cursor in last.
    private string? FocusedId() =>
        (string?)_context.JSInterop.Invocations.Last(i => i.Identifier is "Kraftresults.focusElement" or "Kraftresults.selectInput").Arguments[0];

    private IRenderedComponent<RegisterLifterDialog> RenderDialog() =>
        _context.Render<RegisterLifterDialog>(p => p
            .Add(c => c.MeetSlug, "im-unglinga-2027")
            .Add(c => c.StartDate, new DateOnly(2027, 2, 6))
            .Add(c => c.Window, NominationWindow.Open)
            .Add(c => c.AgeGroups, MeetAgeGroups.Juniors));

    private async Task<IRenderedComponent<RegisterLifterDialog>> ShowAsync()
    {
        IRenderedComponent<RegisterLifterDialog> cut = RenderDialog();
        await cut.InvokeAsync(() => cut.Instance.ShowAsync());
        return cut;
    }

    private async Task<IRenderedComponent<RegisterLifterDialog>> ChooseLifterAsync()
    {
        IRenderedComponent<RegisterLifterDialog> cut = await ShowAsync();
        await ChooseAsync(cut, "Guðný", "gudny-synisdottir");
        return cut;
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        private static readonly List<AthleteSummary> Athletes =
        [
            new("gudny-synisdottir", "Guðný Sýnisdóttir", 2005, "f", [], 3, "Kf. Hvönn", true),
            new("sigrun", "Sigrún Prófsdóttir", 2004, "f", [], 3, "Massi", true),
        ];

        private readonly List<CreateNominationCommand> _registered = [];

        public IReadOnlyList<NominationAgeCategoryOption> Options { get; set; } = [Option("junior", "Unglingaflokkur")];

        public int? Suggested { get; set; }

        public bool NeedsBoardExemption { get; set; }

        public bool FailCheck { get; set; }

        public bool RefuseRegistration { get; set; }

        public TaskCompletionSource? HoldSearch { get; set; }

        public TaskCompletionSource? HoldCheck { get; set; }

        public TaskCompletionSource? HoldRegistration { get; set; }

        public List<string> Checked { get; } = [];

        public CreateNominationCommand? Registered => _registered.LastOrDefault();

        public List<CreateNominationCommand> AllRegistered => _registered;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (path == "/athletes")
            {
                if (HoldSearch is not null)
                {
                    await HoldSearch.Task;
                }

                return Json(Athletes);
            }

            if (path.EndsWith("/nominations/check", StringComparison.Ordinal))
            {
                string slug = request.RequestUri.Query.Split('=')[1];
                Checked.Add(slug);

                if (HoldCheck is not null)
                {
                    await HoldCheck.Task;
                }

                if (FailCheck)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }

                AthleteSummary athlete = Athletes.Single(a => a.Slug == slug);
                IReadOnlyList<string> refusals = NeedsBoardExemption ? [ErrorCodes.NominationsMembershipTooShort] : [];
                return Json(new NominationCandidateCheck(athlete.Slug!, athlete.Name, athlete.Club, refusals, NeedsBoardExemption, null, new DateOnly(2026, 2, 6), Options, Suggested));
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/nominations", StringComparison.Ordinal))
            {
                if (HoldRegistration is not null)
                {
                    await HoldRegistration.Task;
                }

                if (RefuseRegistration)
                {
                    return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(ErrorCodes.NominationsAlreadyRegistered, "Already registered")) };
                }

                _registered.Add((await request.Content!.ReadFromJsonAsync<CreateNominationCommand>(cancellationToken))!);
                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
