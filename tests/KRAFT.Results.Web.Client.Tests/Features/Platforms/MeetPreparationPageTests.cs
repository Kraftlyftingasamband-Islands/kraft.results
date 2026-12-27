using System.Net;
using System.Net.Http.Json;
using System.Reflection;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class MeetPreparationPageTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly PreparationApi _api = new();
    private readonly HttpClient _httpClient;

    public MeetPreparationPageTests()
    {
        _httpClient = new HttpClient(_api) { BaseAddress = new Uri("https://api.example.com") };
        _context.AddAuthorization().SetAuthorized("operator").SetRoles("MeetOperator");
        _context.Services.AddSingleton(_httpClient);
    }

    [Fact]
    public void AdmitsAdminsAndMeetOperators()
    {
        // Act
        AuthorizeAttribute? attribute = typeof(MeetPreparationPage).GetCustomAttribute<AuthorizeAttribute>();

        // Assert
        attribute.ShouldNotBeNull();
        attribute.Roles.ShouldBe("Admin,MeetOperator");
    }

    [Fact]
    public void ShowsEachGroupWithItsClassesAndLotNumbers()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("alda", "Alda Sif", 8, "Konur 57 kg"), Lifter("berg", "Bergdís", 21, "Konur 57 kg"), Lifter("andri", "Andri", 4, "Karlar 66 kg"))]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-card h3").TextContent.ShouldBe("Holl 1"));
        cut.Find(".prep-card-head .prep-muted").TextContent.ShouldBe("3 keppendur, Pallur 1");
        cut.FindAll(".prep-class b").Select(b => b.TextContent).ShouldBe(["Konur 57 kg", "Karlar 66 kg"]);
        cut.FindAll(".prep-class li i").Select(i => i.TextContent).ShouldBe(["8", "21", "4"]);
    }

    [Fact]
    public void WarnsAboutAGroupOverTheMaximum()
    {
        // Arrange
        _api.Current = Preparation(maxGroupSize: 2, groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"), Lifter("b", "B", 2, "Karlar 83 kg"), Lifter("c", "C", 3, "Karlar 83 kg"))]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-warning").TextContent.ShouldBe("Fleiri en 2 keppendur eru í hollinu."));
    }

    [Fact]
    public void ListsLiftersWithoutAGroupUnderAnHolls()
    {
        // Arrange
        _api.Current = Preparation(unplaced: [Lifter("late", "Seinn Sigurðsson", null, "Karlar 93 kg")]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-card--unplaced h3").TextContent.ShouldBe("Án holls"));
        cut.Find(".prep-card--unplaced li i").TextContent.ShouldBe("–");
    }

    [Fact]
    public void SaysWhenRegistrationCloses_AndDisablesDrawingAndProposing_WhileItIsOpen()
    {
        // Arrange
        _api.Current = Preparation(isRegistrationOpen: true, closesOn: new DateOnly(2027, 2, 20));

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-notice").TextContent.ShouldContain("Skráning er opin til 20.02.2027."));
        cut.FindAll(".prep-header button").ShouldAllBe(b => b.HasAttribute("disabled"));
    }

    [Fact]
    public void ExplainsThatAnInternationalMeetIsNotPreparedHere()
    {
        // Arrange
        _api.LoadError = (HttpStatusCode.Conflict, ErrorCodes.PreparationInternationalMeet);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-load-error").TextContent.ShouldBe("Alþjóðleg mót eru ekki undirbúin hér."));
    }

    [Fact]
    public void MovesAClassToTheChosenGroup()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"), Lifter("b", "B", 2, "Karlar 83 kg")), Group(2)]);
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".prep-card").Count.ShouldBe(2));

        // Act
        cut.Find("button[aria-label='Færa Karlar 83 kg']").Click();
        cut.FindAll(".prep-move-targets button").Single(b => b.TextContent == "Holl 2").Click();

        // Assert
        cut.WaitForAssertion(() => _api.Moves.ShouldHaveSingleItem().ShouldBe(new MoveLiftersCommand(["a", "b"], 2), MoveComparer.Instance));
    }

    [Fact]
    public void ShowsTheReasonWhenACorrectedLotNumberIsTaken()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "Ari", 1, "Karlar 83 kg"))]);
        _api.LotError = ErrorCodes.PreparationLotNumberTaken;
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".prep-name").TextContent.ShouldBe("Ari"));

        // Act
        cut.Find(".prep-name").Click();
        cut.Find(".prep-lot input").Change(5);
        cut.Find(".prep-lot").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-error").TextContent.ShouldBe("Annar keppandi á mótinu hefur þetta rásnúmer."));
    }

    public void Dispose()
    {
        _context.Dispose();
        _httpClient.Dispose();
        _api.Dispose();
    }

    private static PreparationLifter Lifter(string slug, string name, int? lotNo, string classLabel) =>
        new(slug, name, lotNo, classLabel, classLabel);

    private static PreparationGroup Group(int number, params PreparationLifter[] lifters) =>
        new(number, number, 1, 1, DayPart.First, lifters);

    private static MeetPreparation Preparation(
        IReadOnlyList<PreparationGroup>? groups = null,
        IReadOnlyList<PreparationLifter>? unplaced = null,
        int maxGroupSize = 14,
        bool isRegistrationOpen = false,
        DateOnly? closesOn = null) =>
        new(
            "test-meet",
            "Íslandsmót",
            isRegistrationOpen,
            closesOn,
            maxGroupSize,
            HasDrawnLots: true,
            CanDrawLots: !isRegistrationOpen,
            [new PreparationPlatform(1, 1, groups is { Count: > 0 })],
            groups ?? [],
            unplaced ?? []);

    private IRenderedComponent<MeetPreparationPage> Render() =>
        _context.Render<MeetPreparationPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));

    private sealed class MoveComparer : IEqualityComparer<MoveLiftersCommand>
    {
        internal static readonly MoveComparer Instance = new();

        public bool Equals(MoveLiftersCommand? x, MoveLiftersCommand? y) =>
            x is not null && y is not null && x.GroupId == y.GroupId && x.AthleteSlugs.SequenceEqual(y.AthleteSlugs);

        public int GetHashCode(MoveLiftersCommand obj) => obj.GroupId.GetHashCode();
    }

    private sealed class PreparationApi : HttpMessageHandler
    {
        internal MeetPreparation Current { get; set; } = null!;

        internal (HttpStatusCode Status, string Code)? LoadError { get; set; }

        internal string? LotError { get; set; }

        internal List<MoveLiftersCommand> Moves { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Get && path == "/meets/test-meet/preparation")
            {
                return LoadError is (HttpStatusCode status, string code)
                    ? new HttpResponseMessage(status) { Content = JsonContent.Create(new ErrorResponse(code, code)) }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Current) };
            }

            if (path == "/meets/test-meet/preparation/lifters/group")
            {
                Moves.Add((await request.Content!.ReadFromJsonAsync<MoveLiftersCommand>(cancellationToken))!);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path.StartsWith("/meets/test-meet/preparation/lots/", StringComparison.Ordinal) && LotError is not null)
            {
                return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(LotError, LotError)) };
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
