using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets.Registrations;

public sealed class RequestNominationDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeHttpHandler _httpHandler = new();
    private readonly HttpClient _httpClient;

    public RequestNominationDialogTests()
    {
        _httpClient = new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(_httpClient);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task SetsAndDisablesAgeCategory_WhenOneIsOffered()
    {
        // Act
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")]);

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
        age.GetAttribute("value").ShouldBe("junior");
        age.QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["Unglingaflokkur"]);
    }

    [Fact]
    public async Task SendsTheOnlyAgeCategory_WhenOneIsOffered()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")]);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        _httpHandler.Sent.ShouldNotBeNull().AgeCategorySlug.ShouldBe("junior");
    }

    [Fact]
    public async Task KeepsAgeCategoryEnabled_WhenSeveralAreOffered()
    {
        // Act
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur"), Option("open", "Opinn flokkur")]);

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeFalse();
        age.ClassList.ShouldNotContain("select-locked");
        age.QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldBe(["junior", "open"]);
    }

    [Fact]
    public async Task DisablesAgeCategory_WhenChangingARequestWithOneOffered()
    {
        // Act
        IRenderedComponent<RequestNominationDialog> cut = await ChangeAsync([Option("junior", "Unglingaflokkur")]);

        // Assert
        IElement age = cut.Find("select[aria-label=Aldursflokkur]");
        age.HasAttribute("disabled").ShouldBeTrue();
        age.ClassList.ShouldContain("select-locked");
    }

    [Fact]
    public async Task Submit_MovesTheCursorToTheKennitala_AndSendsNothing_WhenOnlyTheKennitalaIsMissing()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")], hasKennitala: false);

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        FocusedId().ShouldBe("request-nomination-dialog-kennitala");
        _httpHandler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Submit_SendsTheTypedKennitala()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")], hasKennitala: false);
        await cut.Find("#request-nomination-dialog-kennitala").InputAsync(new ChangeEventArgs { Value = " 0505052390 " });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        _httpHandler.Sent.ShouldNotBeNull().Kennitala.ShouldBe("0505052390");
    }

    [Theory]
    [InlineData("")]
    [InlineData("0505052390")]
    public async Task Submit_MovesTheCursorToTheClass_AndSendsNothing_WhenNoClassIsChosen(string kennitala)
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")], hasKennitala: false, suggested: null);
        await cut.Find("#request-nomination-dialog-kennitala").InputAsync(new ChangeEventArgs { Value = kennitala });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        FocusedId().ShouldBe("request-nomination-dialog-weight");
        _httpHandler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Submit_MovesTheCursorToTheClass_AndSendsNothing_WhenChangingARequestWithoutAClass()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await ChangeAsync([Option("junior", "Unglingaflokkur"), new("open", "Opinn flokkur", [new(6, "74")])]);
        await cut.Find("#request-nomination-dialog-age").ChangeAsync(new ChangeEventArgs { Value = "open" });

        // Act
        await cut.Find("form").SubmitAsync();

        // Assert
        FocusedId().ShouldBe("request-nomination-dialog-weight");
        _httpHandler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task SecondSubmit_WhileAsking_SendsOnce()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")]);

        // Act
        await SubmitTwiceAsync(cut);

        // Assert
        _httpHandler.Requests.ShouldBe(["POST /meets/im-unglinga-2027/nominations/requests"]);
    }

    [Fact]
    public async Task SecondSubmit_WhileChangingARequest_SendsOnce()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await ChangeAsync([Option("junior", "Unglingaflokkur")]);

        // Act
        await SubmitTwiceAsync(cut);

        // Assert
        _httpHandler.Requests.ShouldBe(["PUT /meets/im-unglinga-2027/nominations/requests/7"]);
    }

    [Fact]
    public async Task Submit_WhileSending_LeavesTheCursor()
    {
        // Arrange
        IRenderedComponent<RequestNominationDialog> cut = await AskAsync([Option("junior", "Unglingaflokkur")], hasKennitala: false);
        await cut.Find("#request-nomination-dialog-kennitala").InputAsync(new ChangeEventArgs { Value = "0505052390" });
        _httpHandler.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task first = cut.Find("form").SubmitAsync();
        await cut.Find("#request-nomination-dialog-kennitala").InputAsync(new ChangeEventArgs { Value = string.Empty });

        // Act
        Task second = cut.Find("form").SubmitAsync();

        // Assert
        FocusedId().ShouldBeNull();
        _httpHandler.Hold.SetResult();
        await Task.WhenAll(first, second);
    }

    [Fact]
    public void SetsUpEnterInTheClassFields_Once()
    {
        // Act
        IRenderedComponent<RequestNominationDialog> cut = _context.Render<RequestNominationDialog>();
        cut.Render();

        // Assert
        _context.JSInterop.VerifyInvoke("Kraftresults.setupEnterSubmit").Arguments.ShouldBe(["request-nomination-dialog"]);
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _httpHandler.Dispose();
    }

    private static NominationAgeCategoryOption Option(string slug, string title) =>
        new(slug, title, [new NominationWeightCategoryOption(5, "69")]);

    private async Task<IRenderedComponent<RequestNominationDialog>> AskAsync(IReadOnlyList<NominationAgeCategoryOption> options, bool hasKennitala = true, int? suggested = 5)
    {
        IRenderedComponent<RequestNominationDialog> cut = _context.Render<RequestNominationDialog>();
        RequestableMeet meet = new(
            MeetSlug: "im-unglinga-2027",
            MeetTitle: "Íslandsmeistaramót unglinga",
            StartDate: new DateOnly(2027, 2, 6),
            IsChampionship: true,
            AgeGroups: MeetAgeGroups.Juniors,
            AnswerBy: new DateOnly(2027, 1, 16),
            ClubTitle: "Kf. Hvönn",
            HasKennitala: hasKennitala,
            Refusals: [],
            JoinedOn: null,
            MemberRequiredFrom: new DateOnly(2026, 2, 6),
            Options: options,
            SuggestedWeightCategoryId: suggested);

        await cut.InvokeAsync(() => cut.Instance.ShowAsync(meet));
        return cut;
    }

    private async Task<IRenderedComponent<RequestNominationDialog>> ChangeAsync(IReadOnlyList<NominationAgeCategoryOption> options)
    {
        IRenderedComponent<RequestNominationDialog> cut = _context.Render<RequestNominationDialog>();
        MyRegistration request = new(
            MeetSlug: "im-unglinga-2027",
            MeetTitle: "Íslandsmeistaramót unglinga",
            StartDate: new DateOnly(2027, 2, 6),
            AgeGroups: MeetAgeGroups.Juniors,
            AgeCategory: "Unglingaflokkur",
            WeightCategory: "69 kg",
            Status: MyRegistrationStatus.Waiting,
            RemovalReason: null,
            Ineligibility: [],
            JoinedOn: null,
            MemberRequiredFrom: new DateOnly(2026, 2, 6),
            NominationId: 7,
            AnswerBy: new DateOnly(2027, 1, 16),
            DeclineReason: null,
            AgeCategorySlug: "junior",
            WeightCategoryId: 5,
            Options: options);

        await cut.InvokeAsync(() => cut.Instance.ShowEditAsync(request));
        return cut;
    }

    private async Task SubmitTwiceAsync(IRenderedComponent<RequestNominationDialog> cut)
    {
        _httpHandler.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task first = cut.Find("form").SubmitAsync();
        Task second = cut.Find("form").SubmitAsync();
        _httpHandler.Hold.SetResult();
        await Task.WhenAll(first, second);
    }

    // The id of the element the dialog last put the cursor in, if any.
    private string? FocusedId() =>
        (string?)_context.JSInterop.Invocations.LastOrDefault(i => i.Identifier == "Kraftresults.focusElement").Arguments?[0];

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public RequestNominationCommand? Sent { get; private set; }

        public List<string> Requests { get; } = [];

        public TaskCompletionSource? Hold { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");

            if (Hold is not null)
            {
                await Hold.Task;
            }

            if (request.Method == HttpMethod.Post && request.RequestUri.AbsolutePath.EndsWith("/nominations/requests", StringComparison.Ordinal))
            {
                Sent = await request.Content!.ReadFromJsonAsync<RequestNominationCommand>(cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            return new HttpResponseMessage(request.Method == HttpMethod.Put ? HttpStatusCode.NoContent : HttpStatusCode.NotFound);
        }
    }
}
