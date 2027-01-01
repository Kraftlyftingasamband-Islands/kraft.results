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
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Count.ShouldBe(5));
        IReadOnlyList<AngleSharp.Dom.IElement> links = cut.FindAll("nav.meet-bar a");
        links.Select(a => (a.TextContent, a.GetAttribute("href"))).ShouldBe(
            [("Mótssíða", "/meets/test-meet"), ("Holl og tímar", "/meets/test-meet/prepare"), ("Vigtun", "/meets/test-meet/weigh-in"), ("Statíf", "/meets/test-meet/racks"), ("Pallur 1", "/meets/test-meet/platforms/1")]);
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
            Sessions = [Session(1, Group(1, Lifter("a", "A", 1, "Karlar 83 kg")), new PreparationGroup(2, 2, 2, 2, null, []))],
        };

        // Act
        cut.FindAll(".prep-header-actions button")[0].Click();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("nav.meet-bar a").Select(a => a.TextContent).ShouldBe(["Mótssíða", "Holl og tímar", "Vigtun", "Statíf", "Pallur 1", "Pallur 2"]));
        _api.ManagementReads.ShouldBe(2);
    }

    [Fact]
    public void LeavesTheMeetBarAlone_WhenASavedChangeKeepsThePlatformsWithGroups()
    {
        // Arrange
        MeetPreparation preparation = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);
        _api.Current = preparation;
        IRenderedComponent<MeetPreparationPage> cut = Render();
        Eventually.Assert(() => _api.ManagementReads.ShouldBe(1));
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
        Eventually.Assert(() => _api.Moves.ShouldHaveSingleItem().ShouldBe(new MoveLiftersCommand(["a", "b"], 2), MoveComparer.Instance));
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
    public void ShowsOneSessionWithoutAHeading_ItsTimesAndTheLaterGroupsEstimate()
    {
        // Arrange
        _api.Current = TwoGroupsInOneSession();

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-header .prep-muted").TextContent.ShouldBe("2 keppendur, áætluð lok 14:00"));
        cut.FindAll(".session h3").ShouldBeEmpty();
        ShownTime(cut).ShouldBe("09:00");
        Times(cut).ShouldBe(["Vigtun lýkur 10:30", "Keppni hefst 11:00", "Áætluð lok 14:00"]);
        cut.FindAll(".prep-card .prep-after").ShouldHaveSingleItem().TextContent.ShouldBe("Lyftir á eftir holli 1, um 11:45 (áætlað)");
        cut.FindAll(".prep-card")[0].QuerySelectorAll(".prep-after").ShouldBeEmpty();
        cut.FindAll("input[type=time]").Count.ShouldBe(1);
        cut.FindAll(".session-hint").ShouldBeEmpty();
        cut.FindAll(".session select").ShouldBeEmpty();
        cut.Markup.ShouldNotContain("hluta dags");
        cut.Markup.ShouldNotContain("Skipta deginum í tvo hluta");
    }

    [Fact]
    public void ShowsTheTimelineOfTheSession_WithTheBreaksBetweenTheLifts()
    {
        // Arrange
        PreparationSession session = Timed(Session(1, Group(1, Lifter("a", "A", 1, "Karlar 83 kg")))) with { Timelines = [Timeline(1)] };
        _api.Current = Preparation(sessions: [session]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".session-timeline li").Select(l => l.TextContent).ShouldBe(
            ["Hnébeygja 11:00–12:30", "Hlé 10 mín.", "Bekkpressa 12:40–14:10", "Hlé 10 mín.", "Réttstöðulyfta 14:20–15:50"]));
        cut.FindAll(".session-platform").ShouldBeEmpty();
        cut.FindAll(".session-after").ShouldBeEmpty();
    }

    [Fact]
    public void HeadsEachTimelineWithItsPlatform_WhenTheSessionHasMoreThanOne()
    {
        // Arrange
        PreparationSession session = Timed(Session(1, Group(1, Lifter("a", "A", 1, "Karlar 83 kg")))) with { Timelines = [Timeline(1), Timeline(2)] };
        _api.Current = Preparation(sessions: [session]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".session-platform").Select(h => h.TextContent).ShouldBe(["Pallur 1", "Pallur 2"]));
        cut.FindAll(".session-timeline").Count.ShouldBe(2);
    }

    [Fact]
    public void ShowsWhenTheAwardsEndAndTheNextSessionCanStart()
    {
        // Arrange
        PreparationSession session = Timed(Session(1, Group(1, Lifter("a", "A", 1, "Karlar 83 kg")))) with
        {
            ExpectedEnd = At(15, 50),
            AwardsUntil = At(16, 20),
            EarliestNextStart = At(16, 30),
        };
        _api.Current = Preparation(sessions: [session]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".session-after").Select(p => p.TextContent).ShouldBe(
            ["Verðlaunaafhending 30 mín., til 16:20", "Næsti mótshluti getur hafist 16:30"]));
    }

    [Fact]
    public void HeadsEachSession_AndSaysThatASuggestedTimeFollowsTheOneBefore()
    {
        // Arrange
        _api.Current = TwoSessions();

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".session h3").Select(h => h.TextContent).ShouldBe(["Mótshluti 1", "Mótshluti 2"]));
        cut.FindAll(".prep-session").Select(s => s.QuerySelectorAll(".prep-card h3").Select(h => h.TextContent).Single()).ShouldBe(["Holl 1", "Holl 2"]);
        ShownTime(cut, session: 1).ShouldBe("12:30");
        cut.FindAll(".session-hint").ShouldHaveSingleItem().TextContent.ShouldBe("Tillaga sem fylgir áætluðum lokum mótshluta 1 þar til tími er sleginn inn.");
    }

    [Fact]
    public void CountsOnlyGroupsWithLiftersOnThePlatform_WhenItNamesTheGroupBefore()
    {
        // Arrange
        PreparationSession session = Timed(Session(
            1,
            Group(1, Lifter("a", "A", 1, "Karlar 83 kg")),
            Group(2),
            Group(3, Lifter("b", "B", 2, "Karlar 83 kg")) with { PlatformId = 2, PlatformNumber = 2 },
            Group(4, Lifter("c", "C", 3, "Karlar 83 kg")) with { EstimatedStart = At(11, 45) }));
        _api.Current = Preparation(sessions: [session]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".prep-after").ShouldHaveSingleItem().TextContent.ShouldBe("Lyftir á eftir holli 1, um 11:45 (áætlað)"));
    }

    [Fact]
    public void OffersTheMeetsDays_AndShowsNoExpectedEnd_WhenItsSessionsAreOnSeveralDays()
    {
        // Arrange
        MeetPreparation oneDay = TwoSessions();
        _api.Current = oneDay with
        {
            Days = [MeetDay, MeetDay.AddDays(1)],
            Sessions = [oneDay.Sessions[0], Session(2, Group(2, Lifter("b", "B", 2, "Karlar 93 kg"))) with { Day = MeetDay.AddDays(1) }],
        };

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".session select").Count.ShouldBe(2));
        cut.FindAll(".session select")[1].QuerySelectorAll("option").Select(o => o.TextContent).ShouldBe(["lau. 24.04.2027", "sun. 25.04.2027"]);
        cut.FindAll(".session select")[1].GetAttribute("value").ShouldBe("2027-04-25");
        cut.Find(".prep-header .prep-muted").TextContent.ShouldBe("2 keppendur");
    }

    [Theory]
    [InlineData(0, 9)]
    [InlineData(1, null)]
    public void SendsTheTypedTimeWithANewDay_ButNeverASuggestedOne(int session, int? hour)
    {
        // Arrange
        _api.Current = TwoSessions() with { Days = [MeetDay, MeetDay.AddDays(1)] };
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".session select").Count.ShouldBe(2));

        // Act
        cut.FindAll(".session select")[session].Change("2027-04-25");

        // Assert
        Eventually.Assert(() => _api.SessionChanges.ShouldHaveSingleItem().ShouldBe(
            (session + 1, new ChangeSessionCommand(MeetDay.AddDays(1), hour is int h ? new TimeOnly(h, 0) : null))));
    }

    [Fact]
    public void SavesATypedTime_WhenTheFieldIsLeft_AndNotWhileItIsTyped()
    {
        // Arrange
        _api.Current = TwoGroupsInOneSession();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => ShownTime(cut).ShouldBe("09:00"));

        // Act
        TimeInput(cut).Change("10:30:00");
        int sentWhileTyping = _api.SessionChanges.Count;
        TimeInput(cut).Blur();

        // Assert
        sentWhileTyping.ShouldBe(0);
        Eventually.Assert(() => _api.SessionChanges.ShouldHaveSingleItem().ShouldBe((1, new ChangeSessionCommand(MeetDay, new TimeOnly(10, 30)))));
    }

    [Fact]
    public async Task SavesATypedTimeOnce_OnEnter_WithoutDisablingTheField()
    {
        // Arrange
        _api.Current = TwoGroupsInOneSession();
        _api.HoldChanges = new TaskCompletionSource();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        await cut.WaitForAssertionAsync(() => ShownTime(cut).ShouldBe("09:00"));
        await TimeInput(cut).ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "10:30:00" });

        // Act
        Task saved = cut.Find(".session form").SubmitAsync();
        await Eventually.AssertAsync(() => _api.SessionChanges.Count.ShouldBe(1));
        bool disabled = TimeInput(cut).HasAttribute("disabled");
        Task left = TimeInput(cut).BlurAsync(new Microsoft.AspNetCore.Components.Web.FocusEventArgs());
        _api.HoldChanges.SetResult();
        await Task.WhenAll(saved, left);

        // Assert
        disabled.ShouldBeFalse();
        _api.SessionChanges.ShouldHaveSingleItem().Command.WeighInFrom.ShouldBe(new TimeOnly(10, 30));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(ErrorCodes.PreparationSessionsOutOfOrder, 0)]
    public async Task PublishesAfterTheTimeBeingSaved_OnlyWhenItIsAccepted(string? refusal, int published)
    {
        // Arrange
        _api.Current = TwoGroupsInOneSession();
        _api.SessionError = refusal;
        _api.HoldChanges = new TaskCompletionSource();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        await cut.WaitForAssertionAsync(() => ShownTime(cut).ShouldBe("09:00"));
        await TimeInput(cut).ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "10:30:00" });

        // Act: pressing the button takes the focus from the field.
        Task left = TimeInput(cut).BlurAsync(new Microsoft.AspNetCore.Components.Web.FocusEventArgs());
        await Eventually.AssertAsync(() => _api.SessionChanges.Count.ShouldBe(1));
        AngleSharp.Dom.IElement publish = cut.FindAll(".prep-header button").Single(b => b.TextContent.Trim() == "Birta dagskrá");
        bool disabled = publish.HasAttribute("disabled");
        Task pressed = publish.ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        int publishedWhileSaving = _api.Requests.Count(IsPublish);
        _api.HoldChanges.SetResult();
        await Task.WhenAll(left, pressed);

        // Assert
        disabled.ShouldBeFalse();
        publishedWhileSaving.ShouldBe(0);
        _api.Requests.Count(IsPublish).ShouldBe(published);
        cut.FindAll(".prep-error").Count.ShouldBe(1 - published);

        static bool IsPublish(string path) => path.EndsWith("/schedule/publish", StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepsAPanelOpenedWhileATimeIsSaved()
    {
        // Arrange
        _api.Current = TwoSessions();
        _api.HoldChanges = new TaskCompletionSource();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        await cut.WaitForAssertionAsync(() => ShownTime(cut).ShouldBe("09:00"));
        await TimeInput(cut).ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "10:30:00" });

        // Act
        Task left = TimeInput(cut).BlurAsync(new Microsoft.AspNetCore.Components.Web.FocusEventArgs());
        await MoveButton(cut, group: 2).ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        _api.HoldChanges.SetResult();
        await left;

        // Assert
        cut.Find(".prep-move-title").TextContent.ShouldBe("Veldu mótshluta fyrir holl 2");
    }

    [Fact]
    public void LetsEnterSubmitTheTime()
    {
        // Arrange
        _api.Current = TwoGroupsInOneSession();

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert: browsers submit a form from a time field only when it has a submit button.
        cut.WaitForAssertion(() => cut.Find(".session form").QuerySelectorAll("button[type=submit]").ShouldHaveSingleItem().HasAttribute("hidden").ShouldBeTrue());
    }

    [Fact]
    public void SendsNothing_WhenTheTimeIsUnchanged()
    {
        // Arrange
        _api.Current = TwoSessions();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".session form").Count.ShouldBe(2));

        // Act
        TimeInput(cut).Change("10:30:00");
        TimeInput(cut).Change("09:00:00");
        TimeInput(cut).Blur();
        cut.FindAll(".session form")[1].Submit();

        // Assert
        _api.SessionChanges.ShouldBeEmpty();
        _api.Requests.ShouldBe(["/meets/test-meet/preparation"]);
    }

    [Fact]
    public void ClearsATypedTime_WhenTheFieldIsEmptied()
    {
        // Arrange
        _api.Current = TwoGroupsInOneSession();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => ShownTime(cut).ShouldBe("09:00"));

        // Act
        TimeInput(cut).Change(string.Empty);
        TimeInput(cut).Blur();

        // Assert
        Eventually.Assert(() => _api.SessionChanges.ShouldHaveSingleItem().ShouldBe((1, new ChangeSessionCommand(MeetDay, null))));
    }

    [Fact]
    public void ShowsASuggestionAgain_AndSendsNothing_WhenItsFieldIsEmptied()
    {
        // Arrange
        _api.Current = TwoSessions();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll("input[type=time]").Count.ShouldBe(2));

        // Act
        TimeInput(cut, session: 1).Change(string.Empty);
        TimeInput(cut, session: 1).Blur();

        // Assert
        ShownTime(cut, session: 1).ShouldBe("12:30");
        _api.SessionChanges.ShouldBeEmpty();
    }

    [Fact]
    public void SaysWhyATimeIsRefused_AndShowsTheSavedOneAgain()
    {
        // Arrange
        _api.Current = TwoGroupsInOneSession();
        _api.SessionError = ErrorCodes.PreparationSessionsOutOfOrder;
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => ShownTime(cut).ShouldBe("09:00"));

        // Act
        TimeInput(cut).Change("16:00:00");
        TimeInput(cut).Blur();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-error").TextContent.ShouldBe("Vigtun verður að hefjast á eftir vigtun mótshlutans á undan og á undan vigtun þess næsta."));
        ShownTime(cut).ShouldBe("09:00");
    }

    [Fact]
    public void MovesAGroup_ToTheChosenSessionOrANewOne()
    {
        // Arrange: session 2 has room, session 3 has three groups on the platform.
        _api.Current = Preparation(sessions: [Session(1, Group(1), Group(2)), Session(2, Group(3)), Session(3, Group(4), Group(5), Group(6))]);
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".prep-card").Count.ShouldBe(6));

        // Act
        MoveButton(cut, group: 2).Click();

        // Assert
        cut.Find(".prep-move-title").TextContent.ShouldBe("Veldu mótshluta fyrir holl 2");
        cut.FindAll(".prep-move-targets button").Select(b => b.TextContent).ShouldBe(["Mótshluti 2", "Nýr mótshluti", "Hætta við"]);

        cut.FindAll(".prep-move-targets button")[0].Click();
        Eventually.Assert(() => _api.GroupChanges.ShouldBe([(2, new ChangeGroupCommand(1, 2))]));
        cut.WaitForAssertion(() => cut.FindAll(".prep-move").ShouldBeEmpty());

        MoveButton(cut, group: 2).Click();
        cut.FindAll(".prep-move-targets button")[1].Click();
        Eventually.Assert(() => _api.GroupChanges[^1].ShouldBe((2, new ChangeGroupCommand(1, null))));
    }

    [Fact]
    public void OffersNoNewSession_ToAGroupAloneInItsOwn_AndClosesThePanelOnCancel()
    {
        // Arrange
        _api.Current = TwoSessions();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".prep-card").Count.ShouldBe(2));

        // Act
        MoveButton(cut, group: 2).Click();

        // Assert
        cut.FindAll(".prep-move-targets button").Select(b => b.TextContent).ShouldBe(["Mótshluti 1", "Hætta við"]);
        cut.FindAll(".prep-move-targets button")[1].Click();
        cut.FindAll(".prep-move").ShouldBeEmpty();
    }

    [Fact]
    public void KeepsTheSession_WhenTheGroupsPlatformChanges()
    {
        // Arrange
        _api.Current = TwoSessions() with { Platforms = [new PreparationPlatform(1, 1, true), new PreparationPlatform(7, 2, false)] };
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".prep-platform select").Count.ShouldBe(2));

        // Act
        cut.FindAll(".prep-platform select")[1].Change("7");

        // Assert
        Eventually.Assert(() => _api.GroupChanges.ShouldBe([(2, new ChangeGroupCommand(7, 2))]));
    }

    [Theory]
    [InlineData(3, 16, 50, "Þrjú holl eru í mótshlutanum. Keppnin stendur þá í um 5 klst. og 50 mín., til 16:50.")]
    [InlineData(3, 16, 0, "Þrjú holl eru í mótshlutanum. Keppnin stendur þá í um 5 klst., til 16:00.")]
    [InlineData(4, 11, 50, "4 holl eru í mótshlutanum. Keppnin stendur þá í um 50 mín., til 11:50.")]
    public void WarnsAboutTheLengthOfASessionWithThreeGroups(int groups, int endHour, int endMinute, string warning)
    {
        // Arrange
        PreparationSession session = Timed(Session(1, [.. Enumerable.Range(1, groups).Select(n => Group(n, Lifter($"l{n}", "A", n, "Karlar 83 kg")))]));
        _api.Current = Preparation(sessions: [session with { ExpectedEnd = At(endHour, endMinute) }]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".session-warning").TextContent.ShouldBe(warning));
    }

    [Fact]
    public void WarnsWithoutALength_WhenASessionWithThreeGroupsHasNoTime()
    {
        // Arrange
        _api.Current = Preparation(sessions: [Session(1, [.. Enumerable.Range(1, 3).Select(n => Group(n, Lifter($"l{n}", "A", n, "Karlar 83 kg")))])]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".session-warning").TextContent.ShouldBe("Þrjú holl eru í mótshlutanum."));
    }

    [Fact]
    public void DoesNotWarn_WhenAnEmptyGroupMakesThree()
    {
        // Arrange
        _api.Current = Preparation(sessions: [Session(1, Group(1, Lifter("a", "A", 1, "Karlar 83 kg")), Group(2, Lifter("b", "B", 2, "Karlar 83 kg")), Group(3))]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".prep-card").Count.ShouldBe(3));
        cut.FindAll(".session-warning").ShouldBeEmpty();
    }

    [Fact]
    public void AsksBeforeItProposesGroupsAgain()
    {
        // Arrange
        _api.Current = TwoSessions();
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".prep-header button").ShouldContain(b => b.TextContent.Trim() == "Stinga aftur upp á hollum"));

        // Act
        cut.FindAll(".prep-header button").Single(b => b.TextContent.Trim() == "Stinga aftur upp á hollum").Click();

        // Assert
        _context.JSInterop.VerifyInvoke("Kraftresults.showDialog").Arguments[0].ShouldBe("propose-groups-dialog");
        _api.Proposals.ShouldBe(0);
        cut.Find(".confirm-dialog-title").TextContent.ShouldBe("Stinga aftur upp á hollum?");
        cut.Find(".confirm-dialog-message").TextContent.ShouldBe("Ný tillaga kemur í stað hollanna sem eru fyrir. Breytingar á hollum, pöllum og tímum glatast. Rásnúmer haldast óbreytt.");
        cut.Find(".btn-cancel").TextContent.ShouldBe("Hætta við");
        cut.Find(".btn-cancel").HasAttribute("autofocus").ShouldBeTrue();
        cut.Find(".btn-confirm").TextContent.Trim().ShouldBe("Stinga upp á hollum");

        cut.Find(".btn-confirm").Click();
        Eventually.Assert(() => _api.Proposals.ShouldBe(1));
        _context.JSInterop.VerifyInvoke("Kraftresults.closeDialog");
    }

    [Fact]
    public void ProposesGroupsAtOnce_WhenTheMeetHasNone()
    {
        // Arrange
        _api.Current = Preparation(unplaced: [Lifter("a", "A", 1, "Karlar 83 kg")]);
        IRenderedComponent<MeetPreparationPage> cut = Render();
        cut.WaitForAssertion(() => cut.FindAll(".prep-header button").ShouldContain(b => b.TextContent.Trim() == "Stinga upp á hollum"));

        // Act
        cut.FindAll(".prep-header button").Single(b => b.TextContent.Trim() == "Stinga upp á hollum").Click();

        // Assert
        Eventually.Assert(() => _api.Proposals.ShouldBe(1));
        _context.JSInterop.VerifyNotInvoke("Kraftresults.showDialog");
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
        sentence.NextElementSibling!.ClassList.ShouldContain("prep-session");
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
    public void ShowsOnlyTheField_AndAsksForATime_WhenTheSessionHasNone()
    {
        // Arrange
        _api.Current = Preparation(groups: [Group(1, Lifter("a", "A", 1, "Karlar 83 kg"))]);

        // Act
        IRenderedComponent<MeetPreparationPage> cut = Render();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".prep-header .prep-muted").TextContent.ShouldBe("1 keppandi"));
        TimeInput(cut).GetAttribute("value").ShouldBeNullOrEmpty();
        Times(cut).ShouldBeEmpty();
        cut.Find(".session-hint").TextContent.ShouldBe("Sláðu inn hvenær vigtun hefst.");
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
        Eventually.Assert(() => _api.ScheduleRequests.ShouldBe([HttpMethod.Post]));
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
        Eventually.Assert(() => _api.ScheduleRequests.ShouldBe([HttpMethod.Delete]));
    }

    [Theory]
    [InlineData("Preparation.SessionWithoutWeighIn", "Sláðu inn hvenær vigtun hefst áður en dagskráin er birt.")]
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

    private static PreparationTimeline Timeline(int platformNumber) => new(
        platformNumber,
        [
            new PreparationLift(Discipline.Squat, At(11, 0), At(12, 30)),
            new PreparationLift(Discipline.Bench, At(12, 40), At(14, 10)),
            new PreparationLift(Discipline.Deadlift, At(14, 20), At(15, 50)),
        ]);

    private static PreparationLifter Lifter(string slug, string name, int? lotNo, string classLabel) =>
        new(slug, name, lotNo, classLabel, classLabel);

    private static PreparationGroup Group(int number, params PreparationLifter[] lifters) =>
        new(number, number, 1, 1, null, lifters);

    private static PreparationSession Session(int number, params PreparationGroup[] groups) =>
        new(number, number, MeetDay, null, false, null, null, null, [], null, null, groups);

    // Weigh-in from 9:00, lifting from 11:00 to 14:00.
    private static PreparationSession Timed(PreparationSession session) =>
        session with { WeighInFrom = At(9, 0), WeighInTo = At(10, 30), StartsAt = At(11, 0), ExpectedEnd = At(14, 0) };

    private static MeetPreparation TwoGroupsInOneSession() => Preparation(
        sessions: [Timed(Session(1, Group(1, Lifter("a", "A", 1, "Karlar 83 kg")), Group(2, Lifter("b", "B", 2, "Karlar 93 kg")) with { EstimatedStart = At(11, 45) }))],
        expectedEnd: At(14, 0));

    // The second session's time is suggested from the end of the first.
    private static MeetPreparation TwoSessions() => Preparation(
        sessions:
        [
            Timed(Session(1, Group(1, Lifter("a", "A", 1, "Karlar 83 kg")))),
            Session(2, Group(2, Lifter("b", "B", 2, "Karlar 93 kg"))) with { WeighInFrom = At(12, 30), IsWeighInSuggested = true, WeighInTo = At(14, 0), StartsAt = At(14, 30), ExpectedEnd = At(17, 0) },
        ],
        expectedEnd: At(17, 0));

    private static MeetPreparation Preparation(
        IReadOnlyList<PreparationGroup>? groups = null,
        IReadOnlyList<PreparationSession>? sessions = null,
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
            [new PreparationPlatform(1, 1, groups is { Count: > 0 } || sessions is { Count: > 0 })],
            sessions ?? (groups is null ? [] : [Session(1, [.. groups])]),
            unplaced ?? [],
            [MeetDay],
            publishedAt,
            updatedAt ?? publishedAt,
            expectedEnd);

    private static DateTime At(int hour, int minute) => MeetDay.ToDateTime(new TimeOnly(hour, minute));

    private static AngleSharp.Dom.IElement TimeInput(IRenderedComponent<MeetPreparationPage> cut, int session = 0) =>
        cut.FindAll(".session input[type=time]")[session];

    private static string ShownTime(IRenderedComponent<MeetPreparationPage> cut, int session = 0) =>
        TimeInput(cut, session).GetAttribute("value")![..5];

    private static IEnumerable<string> Times(IRenderedComponent<MeetPreparationPage> cut) =>
        cut.FindAll(".session dl div").Select(d => $"{d.QuerySelector("dt")!.TextContent} {d.QuerySelector("dd")!.TextContent}");

    private static AngleSharp.Dom.IElement MoveButton(IRenderedComponent<MeetPreparationPage> cut, int group) =>
        cut.Find($"section[aria-labelledby=group-{group}]").QuerySelectorAll("button").Single(b => b.TextContent == "Færa holl");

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

        internal List<(int SessionId, ChangeSessionCommand Command)> SessionChanges { get; } = [];

        internal List<(int GroupId, ChangeGroupCommand Command)> GroupChanges { get; } = [];

        internal int Proposals { get; private set; }

        internal string? SessionError { get; set; }

        // Keeps a change to a session unanswered until it is set.
        internal TaskCompletionSource? HoldChanges { get; set; }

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
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new MeetManagement(false, true, true, platforms, false, false)) };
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

            if (path == "/meets/test-meet/preparation/groups/proposal")
            {
                Proposals++;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path.StartsWith("/meets/test-meet/preparation/sessions/", StringComparison.Ordinal))
            {
                SessionChanges.Add((IdOf(path), (await request.Content!.ReadFromJsonAsync<ChangeSessionCommand>(cancellationToken))!));

                if (HoldChanges is not null)
                {
                    await HoldChanges.Task;
                }

                return SessionError is not null
                    ? new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new ErrorResponse(SessionError, SessionError)) }
                    : new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Put && path.StartsWith("/meets/test-meet/preparation/groups/", StringComparison.Ordinal))
            {
                GroupChanges.Add((IdOf(path), (await request.Content!.ReadFromJsonAsync<ChangeGroupCommand>(cancellationToken))!));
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

        private static int IdOf(string path) => int.Parse(path.Split('/')[^1], System.Globalization.CultureInfo.InvariantCulture);
    }
}
