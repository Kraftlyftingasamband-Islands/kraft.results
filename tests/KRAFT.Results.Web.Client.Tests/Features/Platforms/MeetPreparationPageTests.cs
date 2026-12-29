using System.Net;
using System.Net.Http.Json;
using System.Reflection;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Features.Platforms;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class MeetPreparationPageTests : IDisposable
{
    private static readonly DateOnly MeetDay = new(2027, 4, 24);
    private static readonly GroupTimes NoTimes = new(null, null, null);

    private readonly BunitContext _context = new();
    private readonly PreparationApi _api = new();
    private readonly HttpClient _httpClient;

    public MeetPreparationPageTests()
    {
        _httpClient = new HttpClient(_api) { BaseAddress = new Uri("https://api.example.com") };
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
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
    public void ShowsTheMeetBar_WithHollOgTimarAsTheCurrentPage_AndNoLinksOfItsOwn()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(4));
        IReadOnlyList<AngleSharp.Dom.IElement> links = cut.FindAll("nav.meet-bar a");
        links.Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe(
            [("Mótssíða", "/meets/test-meet"), ("Holl og tímar", "/meets/test-meet/prepare"), ("Vigtun", "/meets/test-meet/weigh-in"), ("Pallur 1", "/meets/test-meet/platforms/1")]);
        cut.FindAll("nav.meet-bar a[aria-current='page']").ShouldHaveSingleItem().TextContent.ShouldBe("Holl og tímar");
        cut.FindAll("nav").ShouldHaveSingleItem();
        cut.FindAll("a").ShouldNotContain(a => a.TextContent == "Til baka á mótssíðu");
        cut.FindComponents<WeighInPart>().ShouldBeEmpty();
        _api.Requests.ShouldBe(["/meets/test-meet/preparation"]);
    }

    [Fact]
    public void ReadsTheMeetBarAgain_WhenASavedChangeGivesAnotherPlatformAGroup()
    {
        // Arrange
        MeetPreparation onePlatform = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        _api.Current = onePlatform;
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldContain("Pallur 1"));
        _api.AfterChange = onePlatform with
        {
            Platforms = [new PreparationPlatform(1, 1, true), new PreparationPlatform(2, 2, true)],
            Groups = [Group(1, Lifter("a", "A", 1, "Karlar 83 kg")), new PreparationGroup(2, 2, 2, 2, DayPart.First, [], NoTimes)],
        };

        // Act
        cut.FindAll(".prep-header-actions button")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Holl og tímar", "Vigtun", "Pallur 1", "Pallur 2"]));
        _api.ManagementReads.ShouldBe(2);
    }

    [Fact]
    public void LeavesTheMeetBarAlone_WhenASavedChangeKeepsThePlatformsWithGroups()
    {
        // Arrange
        MeetPreparation preparation = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        _api.Current = preparation;
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => _api.ManagementReads.ShouldBe(1));
        _api.AfterChange = preparation with { HasDrawnLots = false };

        // Act
        cut.FindAll(".prep-header-actions button")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".prep-header-actions button")[0].TextContent.Trim().ShouldBe("Draga rásnúmer"));
        _api.ManagementReads.ShouldBe(1);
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

    [Fact]
    public void ShowsEachGroupsTimes_AndTheExpectedEnd()
    {
        // Arrange
        GroupTimes times = new(At(11, 0), At(9, 0), At(10, 30));
        _api.Current = Preparation(groups: [TimedGroup(1, times, Lifter("a", "A", 1, "Karlar 83 kg"))], expectedEnd: At(15, 50));

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-header h2").TextContent.ShouldBe("Holl og tímar"));
        cut.Find(".prep-header .prep-muted").TextContent.ShouldBe("1 keppandi, áætluð lok 15:50");
        TimeInput(cut, "Keppni hefst").GetAttribute("value").ShouldBe("11:00");
        TimeInput(cut, "Vigtun frá").GetAttribute("value").ShouldBe("09:00");
        TimeInput(cut, "Vigtun til").GetAttribute("value").ShouldBe("10:30");
        cut.FindAll("input[type=time]").Count.ShouldBe(3);
        cut.Markup.ShouldNotContain("Búnaðarskoðun frá");
        cut.Markup.ShouldNotContain("Búnaðarskoðun til");
    }

    [Fact]
    public void SaysOnceAboveTheGroups_ThatTheEquipmentIsCheckedBeforeOrDuringTheWeighIn()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg")), Group(2, Lifter("b", "B", 2, "Karlar 93 kg"))]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".prep-card").Count.ShouldBe(2));
        AngleSharp.Dom.IElement sentence = cut.FindAll(".prep-equipment-check").ShouldHaveSingleItem();
        sentence.TextContent.ShouldBe("Búnaðarskoðun fyrir eða á meðan á vigtun stendur");
        sentence.NextElementSibling!.ClassList.ShouldContain("prep-groups");
    }

    [Fact]
    public void SaysNothingAboutTheEquipmentCheck_WhenTheMeetHasNoGroup()
    {
        // Arrange
        _api.Current = Preparation(unplaced: [Lifter("a", "A", 1, "Karlar 83 kg")]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-header h2").TextContent.ShouldBe("Holl og tímar"));
        cut.FindAll(".prep-equipment-check").ShouldBeEmpty();
    }

    [Fact]
    public void LeavesOutTheExpectedEnd_WhenNoGroupHasAStart()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-header .prep-muted").TextContent.ShouldBe("1 keppandi"));
        TimeInput(cut, "Keppni hefst").GetAttribute("value").ShouldBeEmpty();
    }

    [Fact]
    public void SendsEveryTime_WithTheTypedTimeOnTheStoredDate()
    {
        // Arrange
        DateTime secondDay = new(2027, 4, 25, 9, 0, 0, DateTimeKind.Utc);
        GroupTimes times = new(new DateTime(2027, 4, 25, 11, 0, 0, DateTimeKind.Utc), secondDay, null);
        _api.Current = Preparation(groups: [TimedGroup(7, times, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => TimeInput(cut, "Keppni hefst").GetAttribute("value").ShouldBe("11:00"));

        // Act
        TimeInput(cut, "Keppni hefst").Change("12:30");

        // Assert
        cut.WaitForAssertion(() => _api.TimeChanges.ShouldHaveSingleItem().ShouldBe(
            (7, new ChangeGroupTimesCommand(new DateTime(2027, 4, 25, 12, 30, 0, DateTimeKind.Utc), secondDay, null))));
    }

    [Fact]
    public void PutsATypedTimeOnTheMeetsFirstDay_WhenTheFieldWasEmpty()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(3, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll("input[type=time]").Count.ShouldBe(3));

        // Act
        TimeInput(cut, "Vigtun til").Change("10:30");

        // Assert
        cut.WaitForAssertion(() => _api.TimeChanges.ShouldHaveSingleItem().ShouldBe(
            (3, new ChangeGroupTimesCommand(null, null, MeetDay.ToDateTime(new TimeOnly(10, 30))))));
    }

    [Fact]
    public void ClearsATime_WhenItsFieldIsEmptied()
    {
        // Arrange
        GroupTimes times = new(At(11, 0), At(9, 0), At(10, 30));
        _api.Current = Preparation(groups: [TimedGroup(1, times, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => TimeInput(cut, "Vigtun frá").GetAttribute("value").ShouldBe("09:00"));

        // Act
        TimeInput(cut, "Vigtun frá").Change(string.Empty);

        // Assert
        cut.WaitForAssertion(() => _api.TimeChanges.ShouldHaveSingleItem().Command.ShouldBe(
            new ChangeGroupTimesCommand(At(11, 0), null, At(10, 30))));
    }

    [Fact]
    public void PublishesTheSchedule_AndSaysItIsNotPublishedBefore()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".prep-schedule-status").TextContent.ShouldBe("Dagskráin er ekki birt. Aðeins stjórnendur og mótsstjórar sjá tímana."));

        // Act
        cut.FindAll(".prep-header button").Single(b => b.TextContent == "Birta dagskrá").Click();

        // Assert
        cut.WaitForAssertion(() => _api.ScheduleRequests.ShouldBe([HttpMethod.Post]));
    }

    [Fact]
    public void OffersToUnpublish_AndSaysWhenThePublishedScheduleWasLastUpdated()
    {
        // Arrange
        _api.Current = Preparation(
            groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))],
            publishedAt: new DateTime(2027, 4, 19, 10, 0, 0, DateTimeKind.Utc),
            updatedAt: new DateTime(2027, 4, 20, 14, 5, 0, DateTimeKind.Utc));
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.Find(".prep-schedule-status").TextContent.ShouldBe("Dagskráin er birt. Síðast uppfært 20.04.2027 kl. 14:05"));
        cut.FindAll(".prep-header button").ShouldNotContain(b => b.TextContent == "Birta dagskrá");

        // Act
        cut.FindAll(".prep-header button").Single(b => b.TextContent == "Hætta við birtingu").Click();

        // Assert
        cut.WaitForAssertion(() => _api.ScheduleRequests.ShouldBe([HttpMethod.Delete]));
    }

    [Theory]
    [InlineData("Preparation.GroupWithoutTime", "Öll holl með keppendum þurfa tíma áður en dagskráin er birt.")]
    [InlineData(ErrorCodes.PreparationRegistrationOpen, "Dagskráin er birt þegar skráningu lýkur.")]
    public void ExplainsWhyTheScheduleCannotBePublished(string code, string message)
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        _api.PublishError = code;
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".prep-header button").ShouldContain(b => b.TextContent == "Birta dagskrá"));

        // Act
        cut.FindAll(".prep-header button").Single(b => b.TextContent == "Birta dagskrá").Click();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-error").TextContent.ShouldBe(message));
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
        new(number, number, 1, 1, DayPart.First, lifters, NoTimes);

    private static PreparationGroup TimedGroup(int number, GroupTimes times, params PreparationLifter[] lifters) =>
        new(number, number, 1, 1, DayPart.First, lifters, times);

    private static MeetPreparation Preparation(
        IReadOnlyList<PreparationGroup>? groups = null,
        IReadOnlyList<PreparationLifter>? unplaced = null,
        int maxGroupSize = 14,
        bool isRegistrationOpen = false,
        DateOnly? closesOn = null,
        DateTime? publishedAt = null,
        DateTime? updatedAt = null,
        DateTime? expectedEnd = null) =>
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
            unplaced ?? [],
            MeetDay,
            publishedAt,
            updatedAt ?? publishedAt,
            expectedEnd);

    private static DateTime At(int hour, int minute) => MeetDay.ToDateTime(new TimeOnly(hour, minute));

    private static AngleSharp.Dom.IElement TimeInput(IRenderedComponent<MeetPreparationPage> cut, string label) =>
        cut.Find($"input[type=time][aria-label='{label}']");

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

        internal List<(int GroupId, ChangeGroupTimesCommand Command)> TimeChanges { get; } = [];

        internal List<HttpMethod> ScheduleRequests { get; } = [];

        internal string? PublishError { get; set; }

        // What the page reads after its next change.
        internal MeetPreparation? AfterChange { get; set; }

        internal int ManagementReads { get; private set; }

        // The page's own requests; the meet bar's are counted apart in ManagementReads.
        internal List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;

            // A Mótsstjóri's bar on a meet day: "Pallur" for each platform with a group.
            if (path == "/meets/test-meet/management")
            {
                ManagementReads++;
                int[] platforms = [.. (Current?.Platforms ?? []).Where(p => p.HasGroups).Select(p => p.Number)];
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new MeetManagement(false, true, platforms, false, false)) };
            }

            Requests.Add(path);

            if (request.Method != HttpMethod.Get && AfterChange is not null)
            {
                Current = AfterChange;
                AfterChange = null;
            }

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

            if (path.StartsWith("/meets/test-meet/preparation/groups/", StringComparison.Ordinal) && path.EndsWith("/times", StringComparison.Ordinal))
            {
                int groupId = int.Parse(path.Split('/')[5], System.Globalization.CultureInfo.InvariantCulture);
                TimeChanges.Add((groupId, (await request.Content!.ReadFromJsonAsync<ChangeGroupTimesCommand>(cancellationToken))!));
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path == "/meets/test-meet/preparation/schedule/publish")
            {
                ScheduleRequests.Add(request.Method);
                return PublishError is not null
                    ? new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(PublishError, PublishError)) }
                    : new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path.StartsWith("/meets/test-meet/preparation/lots/", StringComparison.Ordinal) && LotError is not null)
            {
                return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = JsonContent.Create(new ErrorResponse(LotError, LotError)) };
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
