using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Web.Client.Components;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Components;

public sealed class GlobalSearchTests : IDisposable
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(3);

    private readonly BunitContext _context = new();
    private readonly SearchHttpMessageHandler _handler = new();

    public GlobalSearchTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
#pragma warning disable CA2000 // HttpClient lifetime is managed by the DI container.
        _context.Services.AddSingleton(new HttpClient(_handler) { BaseAddress = new Uri("http://localhost") });
#pragma warning restore CA2000
    }

    [Fact]
    public void RendersLabelledSearchCombobox()
    {
        // Act
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Assert
        IElement input = cut.Find("input[type='search']");
        string inputId = input.GetAttribute("id").ShouldNotBeNull();
        input.ShouldSatisfyAllConditions(
            () => input.GetAttribute("placeholder").ShouldBe("Leita að keppanda eða móti"),
            () => input.GetAttribute("role").ShouldBe("combobox"),
            () => input.GetAttribute("aria-expanded").ShouldBe("false"),
            () => cut.Find($"#{input.GetAttribute("aria-controls")}").GetAttribute("role").ShouldBe("listbox"),
            () => cut.Find($"label[for='{inputId}']").TextContent.ShouldNotBeNullOrWhiteSpace());
    }

    [Fact]
    public async Task DoesNotRequest_WhenTrimmedQueryIsShorterThanTwoCharacters()
    {
        // Arrange
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = " a " });
        await Task.Delay(500, Xunit.TestContext.Current.CancellationToken);

        // Assert
        _handler.RequestedPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task RequestsAthletesAndMeetsWithEscapedTrimmedQuery()
    {
        // Arrange
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "  Jón Jóns " });

        // Assert
        await cut.WaitForAssertionAsync(
            () => _handler.RequestedPaths.Order().ShouldBe(
            [
                "/athletes?search=J%C3%B3n%20J%C3%B3ns",
                "/meets?search=J%C3%B3n%20J%C3%B3ns",
            ]),
            WaitTimeout);
    }

    [Fact]
    public async Task RendersAthleteAndMeetGroups()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", "Massi"), Athlete("jona-jons", "Jóna Jóns", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(3), WaitTimeout);
        List<string> groupLabels = cut.FindAll(".global-search-group-label").Select(x => x.TextContent).ToList();
        List<string> options = cut.FindAll("[role='option']").Select(x => x.TextContent.Trim()).ToList();
        cut.ShouldSatisfyAllConditions(
            () => groupLabels.ShouldBe(["Keppendur", "Mót"]),
            () => options[0].ShouldContain("Jón Jónsson"),
            () => options[0].ShouldContain("Massi"),
            () => options[1].ShouldContain("Jóna Jóns"),
            () => options[2].ShouldContain("Jólamót"),
            () => options[2].ShouldContain("09.12.2023"),
            () => cut.Find("input").GetAttribute("aria-expanded").ShouldBe("true"));
    }

    [Fact]
    public async Task OmitsAthletesWithoutSlug()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete(null, "Jón Slugless", null), Athlete("jona-jons", "Jóna Jóns", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });

        // Assert
        await cut.WaitForAssertionAsync(
            () => cut.FindAll("[role='option']").Select(x => x.TextContent.Trim()).ShouldBe(["Jóna Jóns"]),
            WaitTimeout);
    }

    [Fact]
    public async Task ShowsAtMostFiveResultsPerGroup_NewestMeetsFirst()
    {
        // Arrange
        _handler.Athletes["mót"] = Enumerable.Range(1, 7).Select(i => Athlete($"a-{i}", $"Keppandi {i}", null)).ToList();
        _handler.Meets["mót"] = Enumerable.Range(1, 7).Select(i => Meet($"m-{i}", $"Mót {i}", new DateOnly(2000 + i, 1, 1))).ToList();
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "mót" });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(10), WaitTimeout);
        List<string> optionIds = cut.FindAll("[role='option']").Select(x => x.GetAttribute("data-href")!).ToList();
        optionIds.ShouldBe(
        [
            "/athletes/a-1", "/athletes/a-2", "/athletes/a-3", "/athletes/a-4", "/athletes/a-5",
            "/meets/m-7", "/meets/m-6", "/meets/m-5", "/meets/m-4", "/meets/m-3",
        ]);
    }

    [Fact]
    public async Task ShowsNothingFound_WhenBothGroupsAreEmpty()
    {
        // Arrange
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "zzz" });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find(".global-search-empty").TextContent.ShouldBe("Ekkert fannst"), WaitTimeout);
        cut.FindAll("[role='option']").ShouldBeEmpty();
    }

    [Fact]
    public async Task ArrowUpThenEnter_WhenNothingFound_DoesNotNavigate()
    {
        // Arrange
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "zzz" });
        await cut.WaitForAssertionAsync(() => cut.Find(".global-search-empty").TextContent.ShouldBe("Ekkert fannst"), WaitTimeout);

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        NavigationManager navigationManager = _context.Services.GetRequiredService<NavigationManager>();
        IElement input = cut.Find("input");
        cut.ShouldSatisfyAllConditions(
            () => navigationManager.Uri.ShouldBe("http://localhost/"),
            () => input.GetAttribute("value").ShouldBe("zzz"),
            () => input.HasAttribute("aria-activedescendant").ShouldBeFalse());
    }

    [Fact]
    public async Task EnterOnActiveOption_NavigatesToItsPageAndClearsInput()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        bool navigatedCallbackInvoked = false;
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>(parameters => parameters
            .Add(p => p.OnNavigated, () => navigatedCallbackInvoked = true));
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(2), WaitTimeout);

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        NavigationManager navigationManager = _context.Services.GetRequiredService<NavigationManager>();
        IElement input = cut.Find("input");
        cut.ShouldSatisfyAllConditions(
            () => navigationManager.Uri.ShouldBe("http://localhost/meets/jolamot-2023"),
            () => input.GetAttribute("value").ShouldBeNullOrEmpty(),
            () => input.GetAttribute("aria-expanded").ShouldBe("false"),
            () => navigatedCallbackInvoked.ShouldBeTrue());
    }

    [Fact]
    public async Task ArrowKeys_MoveActiveDescendantWithinOptions()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(2), WaitTimeout);

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        string afterFirstDown = ActiveHref(cut);
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        string afterSecondDown = ActiveHref(cut);
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });

        // Assert
        string activeId = cut.Find("input").GetAttribute("aria-activedescendant").ShouldNotBeNull();
        IElement active = cut.Find($"#{activeId}");
        cut.ShouldSatisfyAllConditions(
            () => afterFirstDown.ShouldBe("/meets/jolamot-2023"),
            () => afterSecondDown.ShouldBe("/meets/jolamot-2023"),
            () => active.GetAttribute("data-href").ShouldBe("/athletes/jon-jonsson"),
            () => active.GetAttribute("aria-selected").ShouldBe("true"));
    }

    [Fact]
    public async Task ArrivingMatches_HighlightFirstMatch()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });

        // Assert
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(2), WaitTimeout);
        IElement first = cut.FindAll("[role='option']")[0];
        cut.ShouldSatisfyAllConditions(
            () => ActiveHref(cut).ShouldBe("/athletes/jon-jonsson"),
            () => first.GetAttribute("aria-selected").ShouldBe("true"),
            () => first.ClassList.ShouldContain("is-active"));
    }

    [Fact]
    public async Task Enter_OpensFirstLifter()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null), Athlete("jona-jons", "Jóna Jóns", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(3), WaitTimeout);

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        CurrentUri().ShouldBe("http://localhost/athletes/jon-jonsson");
    }

    [Fact]
    public async Task Enter_OpensFirstMeet_WhenNoLifterMatches()
    {
        // Arrange
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9)), Meet("jolamot-2022", "Jólamót", new DateOnly(2022, 12, 10))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(2), WaitTimeout);

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        CurrentUri().ShouldBe("http://localhost/meets/jolamot-2023");
    }

    [Fact]
    public async Task Enter_WhenNothingFound_DoesNotNavigate()
    {
        // Arrange
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "zzz" });
        await cut.WaitForAssertionAsync(() => cut.Find(".global-search-empty").TextContent.ShouldBe("Ekkert fannst"), WaitTimeout);

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => CurrentUri().ShouldBe("http://localhost/"),
            () => cut.Find("input").GetAttribute("value").ShouldBe("zzz"));
    }

    [Fact]
    public async Task EnterBeforeAnswerArrives_OpensFirstMatchWhenItArrives()
    {
        // Arrange
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Gates["Jó"] = release.Task;
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        Task search = cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await _handler.GatedRequestReceived.Task.WaitAsync(WaitTimeout, Xunit.TestContext.Current.CancellationToken);

        // Act
        try
        {
            await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        }
        finally
        {
            release.SetResult();
        }

        await search;

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => CurrentUri().ShouldBe("http://localhost/athletes/jon-jonsson"),
            () => cut.Find("input").GetAttribute("value").ShouldBeNullOrEmpty());
    }

    [Fact]
    public async Task EnterBeforeAnswerArrives_WithOlderListShowing_OpensFirstMatchOfNewAnswer()
    {
        // Arrange
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Athletes["Jó"] = [Athlete("jona-jons", "Jóna Jóns", null)];
        _handler.Gates["Jón"] = release.Task;
        _handler.Athletes["Jón"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(1), WaitTimeout);
        Task search = cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jón" });
        await _handler.GatedRequestReceived.Task.WaitAsync(WaitTimeout, Xunit.TestContext.Current.CancellationToken);

        // Act
        string uriBeforeAnswer;
        try
        {
            await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
            uriBeforeAnswer = CurrentUri();
        }
        finally
        {
            release.SetResult();
        }

        await search;

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => uriBeforeAnswer.ShouldBe("http://localhost/"),
            () => CurrentUri().ShouldBe("http://localhost/athletes/jon-jonsson"));
    }

    [Fact]
    public async Task EnterBeforeAnswerArrives_ThenTypingOn_DoesNotOpenAnyMatch()
    {
        // Arrange
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Gates["Jó"] = release.Task;
        _handler.Athletes["Jó"] = [Athlete("jona-jons", "Jóna Jóns", null)];
        _handler.Athletes["Jón"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        Task staleSearch = cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await _handler.GatedRequestReceived.Task.WaitAsync(WaitTimeout, Xunit.TestContext.Current.CancellationToken);

        // Act
        try
        {
            await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
            await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jón" });
        }
        finally
        {
            release.SetResult();
        }

        await staleSearch;

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => CurrentUri().ShouldBe("http://localhost/"),
            () => cut.FindAll("[role='option']").Select(x => x.GetAttribute("data-href")).ShouldBe(["/athletes/jon-jonsson"]));
    }

    [Fact]
    public async Task EnterBeforeAnswerArrives_ThenEscape_DoesNotOpenAnyMatch()
    {
        // Arrange
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Gates["Jó"] = release.Task;
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        Task search = cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await _handler.GatedRequestReceived.Task.WaitAsync(WaitTimeout, Xunit.TestContext.Current.CancellationToken);

        // Act
        try
        {
            await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
            await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        }
        finally
        {
            release.SetResult();
        }

        await search;

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => CurrentUri().ShouldBe("http://localhost/"),
            () => cut.Find("input").GetAttribute("value").ShouldBe("Jó"));
    }

    [Fact]
    public async Task EnterBeforeAnswerArrives_ThenLeavingTheBox_DoesNotOpenAnyMatch()
    {
        // Arrange
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Gates["Jó"] = release.Task;
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        Task search = cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await _handler.GatedRequestReceived.Task.WaitAsync(WaitTimeout, Xunit.TestContext.Current.CancellationToken);

        // Act
        try
        {
            await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
            await cut.Find("input").BlurAsync(new FocusEventArgs());
        }
        finally
        {
            release.SetResult();
        }

        await search;

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => CurrentUri().ShouldBe("http://localhost/"),
            () => cut.Find("input").GetAttribute("value").ShouldBe("Jó"));
    }

    [Fact]
    public async Task EnterBeforeAnswerArrives_WhenSearchFails_DoesNotNavigateAndKeepsInputUsable()
    {
        // Arrange
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Gates["Jó"] = release.Task;
        _handler.FailingQueries.Add("Jó");
        _handler.Athletes["Jón"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        Task search = cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await _handler.GatedRequestReceived.Task.WaitAsync(WaitTimeout, Xunit.TestContext.Current.CancellationToken);

        // Act
        try
        {
            await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        }
        finally
        {
            release.SetResult();
        }

        await search;
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jón" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(1), WaitTimeout);

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => CurrentUri().ShouldBe("http://localhost/"),
            () => cut.Find("input").GetAttribute("value").ShouldBe("Jón"));
    }

    [Fact]
    public async Task ArrowDownAfterEscape_ReopensWithFirstMatchHighlighted()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(2), WaitTimeout);
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => cut.Find("input").GetAttribute("aria-expanded").ShouldBe("true"),
            () => ActiveHref(cut).ShouldBe("/athletes/jon-jonsson"));
    }

    [Fact]
    public async Task ReturningToTheBox_ReopensWithFirstMatchHighlighted()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        _handler.Meets["Jó"] = [Meet("jolamot-2023", "Jólamót", new DateOnly(2023, 12, 9))];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(2), WaitTimeout);
        await cut.Find("input").BlurAsync(new FocusEventArgs());

        // Act
        await cut.Find("input").FocusAsync(new FocusEventArgs());

        // Assert
        cut.ShouldSatisfyAllConditions(
            () => cut.Find("input").GetAttribute("aria-expanded").ShouldBe("true"),
            () => ActiveHref(cut).ShouldBe("/athletes/jon-jonsson"));
    }

    [Fact]
    public async Task Escape_ClosesDropdownAndKeepsText()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.Find("input").GetAttribute("aria-expanded").ShouldBe("true"), WaitTimeout);

        // Act
        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        // Assert
        IElement input = cut.Find("input");
        input.ShouldSatisfyAllConditions(
            () => input.GetAttribute("aria-expanded").ShouldBe("false"),
            () => input.GetAttribute("value").ShouldBe("Jó"));
    }

    [Fact]
    public async Task ClickingOption_NavigatesToItsPage()
    {
        // Arrange
        _handler.Athletes["Jó"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(1), WaitTimeout);

        // Act
        await cut.Find("[role='option']").ClickAsync(new MouseEventArgs());

        // Assert
        _context.Services.GetRequiredService<NavigationManager>().Uri.ShouldBe("http://localhost/athletes/jon-jonsson");
    }

    [Fact]
    public async Task StaleResponse_DoesNotOverwriteNewerResults()
    {
        // Arrange
        TaskCompletionSource releaseStale = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Gates["Jó"] = releaseStale.Task;
        _handler.Athletes["Jó"] = [Athlete("stale", "Úrelt niðurstaða", null)];
        _handler.Athletes["Jón"] = [Athlete("fresh", "Ný niðurstaða", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();
        Task staleSearch = cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await _handler.GatedRequestReceived.Task.WaitAsync(WaitTimeout, Xunit.TestContext.Current.CancellationToken);

        // Act
        try
        {
            await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jón" });
        }
        finally
        {
            releaseStale.SetResult();
        }

        await staleSearch;

        // Assert
        cut.FindAll("[role='option']").Select(x => x.GetAttribute("data-href")).ShouldBe(["/athletes/fresh"]);
    }

    [Fact]
    public async Task ApiError_ShowsNoDropdownAndKeepsInputUsable()
    {
        // Arrange
        _handler.FailingQueries.Add("Jó");
        _handler.Athletes["Jón"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => _handler.RequestedPaths.Count.ShouldBe(2), WaitTimeout);

        // Assert
        cut.Find("input").GetAttribute("aria-expanded").ShouldBe("false");
        cut.FindAll(".global-search-empty").ShouldBeEmpty();
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jón" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(1), WaitTimeout);
    }

    [Fact]
    public async Task MalformedResponse_ShowsNoDropdownAndKeepsInputUsable()
    {
        // Arrange
        _handler.MalformedQueries.Add("Jó");
        _handler.Athletes["Jón"] = [Athlete("jon-jonsson", "Jón Jónsson", null)];
        IRenderedComponent<GlobalSearch> cut = _context.Render<GlobalSearch>();

        // Act
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jó" });
        await cut.WaitForAssertionAsync(() => _handler.RequestedPaths.Count.ShouldBe(2), WaitTimeout);

        // Assert
        cut.Find("input").GetAttribute("aria-expanded").ShouldBe("false");
        await cut.Find("input").InputAsync(new ChangeEventArgs { Value = "Jón" });
        await cut.WaitForAssertionAsync(() => cut.FindAll("[role='option']").Count.ShouldBe(1), WaitTimeout);
    }

    public void Dispose()
    {
        _context.Dispose();
        _handler.Dispose();
    }

    private static string ActiveHref(IRenderedComponent<GlobalSearch> cut)
    {
        string activeId = cut.Find("input").GetAttribute("aria-activedescendant").ShouldNotBeNull();
        return cut.Find($"#{activeId}").GetAttribute("data-href").ShouldNotBeNull();
    }

    private static AthleteSummary Athlete(string? slug, string name, string? club) =>
        new(slug, name, 1990, "m", ["open"], 1, club, false);

    private static MeetSummary Meet(string slug, string title, DateOnly startDate) =>
        new(slug, title, "Reykjavík", startDate, null, "Kraftlyftingar", "Kraftlyftingar", false, false, false, false, 10, MeetAgeGroups.None, false, false);

    private string CurrentUri() => _context.Services.GetRequiredService<NavigationManager>().Uri;

    private sealed class SearchHttpMessageHandler : HttpMessageHandler
    {
        public Dictionary<string, List<AthleteSummary>> Athletes { get; } = [];

        public Dictionary<string, List<MeetSummary>> Meets { get; } = [];

        public Dictionary<string, Task> Gates { get; } = [];

        public TaskCompletionSource GatedRequestReceived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HashSet<string> FailingQueries { get; } = [];

        public HashSet<string> MalformedQueries { get; } = [];

        public ConcurrentQueue<string> RequestedPaths { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri uri = request.RequestUri!;
            RequestedPaths.Enqueue(uri.PathAndQuery);
            string query = Uri.UnescapeDataString(uri.Query["?search=".Length..]);

            if (Gates.TryGetValue(query, out Task? gate))
            {
                GatedRequestReceived.TrySetResult();
                await gate;
            }

            if (FailingQueries.Contains(query))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            if (MalformedQueries.Contains(query))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>", System.Text.Encoding.UTF8, "application/json") };
            }

            object body = uri.AbsolutePath == "/athletes"
                ? Athletes.GetValueOrDefault(query, [])
                : Meets.GetValueOrDefault(query, []);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }
    }
}
