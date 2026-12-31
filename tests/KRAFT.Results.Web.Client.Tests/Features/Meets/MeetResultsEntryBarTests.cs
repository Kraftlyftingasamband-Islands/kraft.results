using System.Net;
using System.Net.Http.Json;

using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Countries;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.Web.Client.Features.Meets;
using KRAFT.Results.Web.Client.Features.Meets.Components.Entry;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Meets;

public sealed class MeetResultsEntryBarTests : IDisposable
{
    private const string AthleteOptionSelector = "#athlete-listbox [id^='athlete-option-']";

    private readonly BunitContext _context = new();
    private readonly List<MeetParticipation> _participations = [];
    private readonly BarApi _api = new();

    [Fact]
    public void FillsClubAgeCategoryAndFocusesBodyWeight_WhenAthleteWithKnownClubIsChosen()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#team-input option").TextContent.ShouldBe("Ármann");
            cut.Find("#age-category-select").InnerHtml.ShouldContain("value=\"junior\"");
            cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse();
        });
        cut.WaitForAssertion(() => FocusedIds().Count.ShouldBe(1));
    }

    [Fact]
    public void ShowsClubDisabled_WhenAthleteIsChosen()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input").HasAttribute("disabled").ShouldBeTrue();
        cut.FindAll("#team-input option").ShouldHaveSingleItem();
    }

    [Fact]
    public void ShowsClubOnMeetDate_WhenItIsNotAClubOption()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Gunnar");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input option").TextContent.ShouldBe("Óþekkt félag");
    }

    [Fact]
    public void ShowsForeignClub_WhenAthletesClubOnMeetDateIsAForeignClub()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Sven");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input option").TextContent.ShouldBe("Svíþjóð");
    }

    [Fact]
    public void ShowsNoClub_WhenAthleteHasNoClubOnMeetDate()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Pétur");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#team-input option").TextContent.ShouldBe("Ekkert félag");
    }

    [Fact]
    public void SearchesAthletesForTheMeet()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        _api.Requests.ShouldContain(r => r.StartsWith("/athletes?search=", StringComparison.Ordinal) && r.Contains("&meet=test-meet", StringComparison.Ordinal));
    }

    [Fact]
    public void ShowsMeetsAgeGroupsAndDisablesAdd_WhenLifterHasNoAllowedCategory()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage(MeetAgeGroups.Masters);

        // Act
        ChooseAthlete(cut, "Örn");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#bodyweight-input").Input("82,5");

        // Assert
        cut.Find(".add-participant-form .form-error").TextContent.ShouldBe("Mótið er aðeins fyrir öldunga.");
        cut.Find("#age-category-select option").TextContent.ShouldBe("–");
        cut.Find(".add-participant-form .submit-btn").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void ShowsDateOfBirthMissingAndDisablesAdd_WhenLifterWithoutDateOfBirthHasNoAllowedCategory()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage(MeetAgeGroups.Masters);

        // Act
        ChooseAthlete(cut, "Dísa");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#bodyweight-input").Input("62,8");

        // Assert
        cut.Find(".add-participant-form .form-error").TextContent.ShouldBe("Fæðingardag vantar");
        cut.Find("#age-category-select option").TextContent.ShouldBe("–");
        cut.Find(".add-participant-form .submit-btn").HasAttribute("disabled").ShouldBeTrue();
    }

    [Theory]
    [InlineData(ErrorCodes.MeetsAgeGroupNotOffered, "Mótið er aðeins fyrir öldunga.")]
    [InlineData(ErrorCodes.MeetsDateOfBirthMissing, "Fæðingardag vantar")]
    public void ShowsRefusalReason_WhenAddIsRefusedForAgeGroups(string code, string expected)
    {
        // Arrange
        _api.PostStatus = HttpStatusCode.Conflict;
        _api.PostErrorCode = code;
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage(MeetAgeGroups.Masters);
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find(".add-participant-form form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".add-participant-form .form-error").TextContent.ShouldBe(expected));
    }

    [Fact]
    public void PostsNoClub_WhenLifterIsAdded()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#bodyweight-input").Input("82,5");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _api.PostedBodies.ShouldHaveSingleItem().ShouldNotContain("ClubId", Case.Insensitive));
    }

    [Fact]
    public void AsksForNoClubList()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        _api.Requests.ShouldNotContain("/teams/options");
    }

    [Fact]
    public void ResetsClubToNoClub_WhenLifterIsAdded()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#team-input option").TextContent.ShouldBe("Ármann"));
        cut.Find("#bodyweight-input").Input("82,5");

        // Act
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-row.is-new").Count.ShouldBe(1));
        cut.Find("#team-input option").TextContent.ShouldBe("Ekkert félag");
    }

    [Fact]
    public void OffersAthleteAlreadyInTheMeetMarkedInTheMeetBeforeTheBirthYear()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "JON-JONSSON"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(1));
        cut.Find(AthleteOptionSelector).QuerySelectorAll(".typeahead-meta > span").Select(span => span.TextContent).ShouldBe(["Í mótinu", "2005"]);
        cut.FindAll("#athlete-listbox li").Select(li => li.TextContent.Trim()).Last().ShouldBe("Stofna nýjan keppanda");
    }

    [Fact]
    public void ListsLiftersInAndOutOfTheMeetInTheSearchOrder_AtMostTen()
    {
        // Arrange
        _api.ManyAthletes = 12;
        _participations.Add(MakeParticipation(1, "Keppandi 03", "keppandi-03"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Keppandi");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(10));
        OptionNames(cut).ShouldBe(Enumerable.Range(1, 10).Select(i => $"Keppandi {i:00}"));
        cut.FindAll(AthleteOptionSelector)[2].QuerySelector(".typeahead-in-meet").ShouldNotBeNull();
        cut.FindAll(".typeahead-in-meet").Count.ShouldBe(1);
    }

    [Fact]
    public void EmptiesSearchAndMovesToTheLiftersAttemptsWithoutSending_WhenAthleteInTheMeetIsPicked()
    {
        // Arrange
        _participations.Add(MakeParticipation(5, "Jón Jónsson", "jon-jonsson"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() => FocusedAttempts().ShouldBe([5]));
        cut.Find("#athlete-input").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeTrue();
        cut.FindAll("#athlete-listbox").ShouldBeEmpty();
        _api.PostedBodies.ShouldBeEmpty();
    }

    [Fact]
    public void MovesToTheLiftersAttemptsWithoutAReason_WhenAthleteInTheMeetWithoutAllowedCategoryIsPicked()
    {
        // Arrange
        _participations.Add(MakeParticipation(5, "Örn Sýnisson", "orn-synisson"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage(MeetAgeGroups.Masters);

        // Act
        ChooseAthlete(cut, "Örn");

        // Assert
        cut.WaitForAssertion(() => FocusedAttempts().ShouldBe([5]));
        cut.FindAll(".add-participant-form .form-error").ShouldBeEmpty();
        _api.PostedBodies.ShouldBeEmpty();
    }

    [Fact]
    public void ShowsPickedLifterHiddenByTheFilterAndKeepsTheFilterOn_WhenAthleteInTheMeetIsPicked()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson", complete: true));
        _participations.Add(MakeParticipation(2, "Gunnar Gunnarsson", "gunnar"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Count.ShouldBe(2));
        cut.Find(".entry-filter-chip").Click();
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Gunnar Gunnarsson"]);

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Jón Jónsson", "Gunnar Gunnarsson"], ignoreOrder: true));
        cut.Find(".entry-filter-chip").GetAttribute("aria-pressed").ShouldBe("true");
        FocusedAttempts().ShouldBe([1]);
    }

    [Fact]
    public void FoldsTheAddForm_WhenAthleteInTheMeetIsPicked()
    {
        // Arrange
        _participations.Add(MakeParticipation(5, "Jón Jónsson", "jon-jonsson"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".add-toggle"));
        cut.Find(".add-toggle").Click();

        // Act
        ChooseAthlete(cut, "Jón");

        // Assert
        cut.WaitForAssertion(() => FocusedAttempts().ShouldBe([5]));
        cut.Find(".add-participant-form").ClassList.ShouldNotContain("is-open");
        cut.Find(".add-toggle").GetAttribute("aria-expanded").ShouldBe("false");
    }

    [Fact]
    public void KeepsTheCursorInTheSearchWithTheNameSelected_WhenLifterWithoutAllowedCategoryIsPicked()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage(MeetAgeGroups.Masters);
        cut.WaitForAssertion(() => cut.Find(".add-toggle"));
        cut.Find(".add-toggle").Click();
        string athleteInputId = FocusedIds().ShouldHaveSingleItem();

        // Act
        ChooseAthlete(cut, "Örn");

        // Assert
        cut.WaitForAssertion(() => _context.JSInterop.Invocations.ShouldContain(i => i.Identifier == "Kraftresults.selectInput" && (string?)i.Arguments[0] == "athlete-input"));
        FocusedIds().ShouldAllBe(id => id == athleteInputId);
        cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Örn Sýnisson");
        cut.Find(".add-participant-form .form-error").TextContent.ShouldBe("Mótið er aðeins fyrir öldunga.");
        cut.Find(".add-participant-form .submit-btn").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void DropsTheAnswerToAnOlderSearch_WhenItArrivesAfterTheAnswerToTheTextInTheBox()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        TaskCompletionSource older = _api.HoldSearch("Gunnar");
        cut.Find("#athlete-input").Input("Gunnar");
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => OptionNames(cut).ShouldBe(["Jón Jónsson"]));

        // Act
        older.SetResult();
        cut.WaitForAssertion(() => _api.AnsweredSearches.ShouldContain(q => q.Contains("search=Gunnar", StringComparison.Ordinal)));
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        cut.WaitForAssertion(() => cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Jón Jónsson"));
    }

    [Fact]
    public void KeepsThePreviousListAndPicksNobodyWithEnterOrTab_WhileTheAnswerToTheTextInTheBoxIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(1));
        _api.HoldSearch("Gunnar");

        // Act
        cut.Find("#athlete-input").Input("Gunnar");
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "Tab" });

        // Assert
        OptionNames(cut).ShouldBe(["Jón Jónsson"]);
        cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Gunnar");
    }

    [Fact]
    public void PicksTheClickedRowOfThePreviousList_WhileTheAnswerToTheTextInTheBoxIsOnItsWay()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(1));
        TaskCompletionSource current = _api.HoldSearch("Gunnar");
        cut.Find("#athlete-input").Input("Gunnar");

        // Act
        cut.Find(AthleteOptionSelector).MouseDown();
        current.SetResult();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Jón Jónsson"));
        cut.WaitForAssertion(() => _api.AnsweredSearches.ShouldContain(q => q.Contains("search=Gunnar", StringComparison.Ordinal)));
        cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Jón Jónsson");
        cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void HighlightsTheFirstRow_WhenTheAnswerArrives()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(1));
        TaskCompletionSource current = _api.HoldSearch("Gunnar");
        cut.Find("#athlete-input").Input("Gunnar");
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("#create-option").GetAttribute("aria-selected").ShouldBe("true");

        // Act
        current.SetResult();

        // Assert
        cut.WaitForAssertion(() => OptionNames(cut).ShouldBe(["Gunnar Gunnarsson"]));
        cut.Find(AthleteOptionSelector).GetAttribute("aria-selected").ShouldBe("true");
        cut.Find("#create-option").GetAttribute("aria-selected").ShouldBe("false");
    }

    [Fact]
    public void EndsSearchListWithCreateRow_WhenAthletesMatch()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));

        // Act
        cut.Find("#athlete-input").Input("Jón");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#athlete-listbox [role='option']").Select(li => li.TextContent.Trim())
            .ShouldBe(["Jón Jónsson2005", "Stofna nýjan keppanda"]));
    }

    [Fact]
    public void ShowsNoMatchAboveCreateRowAndOffersOnlyTheCreateRow_WhenNoAthleteMatches()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));

        // Act
        cut.Find("#athlete-input").Input("Zzz");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#athlete-listbox li").Select(li => li.TextContent.Trim())
            .ShouldBe(["Enginn keppandi fannst", "Stofna nýjan keppanda"]));
        cut.FindAll("#athlete-listbox [role='option']").ShouldHaveSingleItem().Id.ShouldBe("create-option");
        cut.Find("#athlete-input").GetAttribute("aria-activedescendant").ShouldBe("create-option");
    }

    [Fact]
    public void ShowsNoMatchAboveCreateRow_WhenSearchFails()
    {
        // Arrange
        _api.SearchFails = true;
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));

        // Act
        cut.Find("#athlete-input").Input("Jón");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#athlete-listbox li").Select(li => li.TextContent.Trim())
            .ShouldBe(["Enginn keppandi fannst", "Stofna nýjan keppanda"]));
    }

    [Fact]
    public void HighlightsCreateRowAsLastOption_WhenArrowDownPassesTheAthletes()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(1));

        // Act
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        // Assert
        cut.Find("#athlete-input").GetAttribute("aria-activedescendant").ShouldBe("create-option");
        cut.Find("#create-option").GetAttribute("aria-selected").ShouldBe("true");
        cut.Find("#athlete-option-0").GetAttribute("aria-selected").ShouldBe("false");
    }

    [Fact]
    public void OpensNewAthleteDialogWithSearchedName_WhenEnterIsPressedOnCreateRow()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Guðrún Helgadóttir");
        cut.WaitForAssertion(() => cut.Find("#create-option"));

        // Act
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        // Assert
        cut.WaitForAssertion(() => DialogShown().ShouldBeTrue());
        cut.Find("#new-athlete-first-name").GetAttribute("value").ShouldBe("Guðrún");
        cut.Find("#new-athlete-last-name").GetAttribute("value").ShouldBe("Helgadóttir");
    }

    [Fact]
    public void OpensNewAthleteDialog_WhenCreateRowIsClicked()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => cut.Find("#create-option"));

        // Act
        cut.Find("#create-option").MouseDown();

        // Assert
        cut.WaitForAssertion(() => DialogShown().ShouldBeTrue());
        cut.Find("#new-athlete-first-name").GetAttribute("value").ShouldBe("Jón");
    }

    [Fact]
    public void SelectsCreatedAthleteWithClubOnMeetDateAndFocusesBodyWeight_WhenAthleteIsCreated()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        string bodyWeightInputId = FocusedIds().ShouldHaveSingleItem();
        OpenNewAthleteDialog(cut, "Guðrún Helgadóttir");
        cut.Find("#new-athlete-date-of-birth").Change("2001-09-04");
        cut.Find("#new-athlete-gender").Change("f");
        cut.Find("#new-athlete-club").Change("2");

        // Act
        cut.Find("#new-athlete form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Guðrún Helgadóttir");
            cut.Find("#team-input option").TextContent.ShouldBe("Stjarnan");
            cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse();
        });
        _api.CreatedAthletes.ShouldHaveSingleItem().ClubStartDate.ShouldBe(new DateOnly(2024, 1, 1));
        cut.WaitForAssertion(() => FocusedIds().Count.ShouldBe(2));
        FocusedIds()[^1].ShouldBe(bodyWeightInputId);
    }

    [Fact]
    public void FindsCreatedAthleteForTheMeet_WhenAthleteIsCreated()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        OpenNewAthleteDialog(cut, "Guðrún Helgadóttir");
        cut.Find("#new-athlete-date-of-birth").Change("2001-09-04");
        cut.Find("#new-athlete-gender").Change("f");
        cut.Find("#new-athlete-club").Change("2");

        // Act
        cut.Find("#new-athlete form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Guðrún Helgadóttir"));
        _api.Requests.ShouldContain(r => r.StartsWith("/athletes?search=Gu%C3%B0r%C3%BAn", StringComparison.Ordinal) && r.Contains("&meet=test-meet", StringComparison.Ordinal));
    }

    [Fact]
    public void KeepsAddBarAndFocusesAthleteSearch_WhenNewAthleteDialogIsCancelled()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".add-toggle"));
        cut.Find(".add-toggle").Click();
        string athleteInputId = FocusedIds().ShouldHaveSingleItem();
        OpenNewAthleteDialog(cut, "Zzz");

        // Act
        cut.Find("#new-athlete .edit-dialog-cancel").Click();

        // Assert
        _api.CreatedAthletes.ShouldBeEmpty();
        cut.Find("#athlete-input").GetAttribute("value").ShouldBe("Zzz");
        cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeTrue();
        cut.WaitForAssertion(() => FocusedIds().Count.ShouldBe(2));
        FocusedIds()[^1].ShouldBe(athleteInputId);
    }

    [Fact]
    public void AddsLifterHighlightsRowAndMovesToTheirFirstAttempt_WhenBodyWeightIsSubmitted()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".add-toggle"));
        cut.Find(".add-toggle").Click();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        int focusesBeforeAdding = FocusedIds().Count;

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".entry-row.is-new").Count.ShouldBe(1);
            cut.Find(".entry-class").TextContent.ShouldBe("83 kg");
            cut.Find("#athlete-input").GetAttribute("value").ShouldBeNullOrEmpty();
        });
        _api.PostedBodyWeights.ShouldBe([82.5m]);
        cut.WaitForAssertion(() => FocusedAttempts().ShouldBe([1]));
        FocusedIds().Count.ShouldBe(focusesBeforeAdding);
        cut.Find(".add-participant-form").ClassList.ShouldNotContain("is-open");
        _context.JSInterop.Invocations.ShouldNotContain(i => i.Identifier == "Kraftresults.returnToSearch");
    }

    [Fact]
    public void ReturnsToTheSearch_WhenTheTableCannotBeReloadedAfterAdding()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        _api.ParticipationsFail = true;

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => _context.JSInterop.VerifyInvoke("Kraftresults.returnToSearch"));
        FocusedAttempts().ShouldBeEmpty();
        _api.PostedBodyWeights.ShouldBe([82.5m]);
    }

    [Fact]
    public void AddsLifter_WhenAthleteIsChosenWithEnterAndBodyWeightIsSubmittedWithEnter()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input("Jón");
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(1));
        cut.Find("#athlete-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-row.is-new").Count.ShouldBe(1));
        _api.PostedBodyWeights.ShouldBe([82.5m]);
    }

    [Fact]
    public void ShowsAlreadyRegisteredMessage_WhenAddReturnsConflict()
    {
        // Arrange
        _api.PostStatus = HttpStatusCode.Conflict;
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldBe("Keppandi er þegar skráður í þetta mót"));
    }

    [Fact]
    public void ShowsRegisteredClassMessage_WhenRegisteredLifterIsOutsideRegisteredClass()
    {
        // Arrange
        _api.Awaiting = [new AwaitingWeighInLifter("jon-jonsson", "Jón Jónsson", "junior", "Unglingaflokkur", 4, "74", "Ármann")];
        _api.PostStatus = HttpStatusCode.Conflict;
        _api.PostErrorCode = ErrorCodes.MeetsOutsideRegisteredWeightClass;
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("82,45");
        cut.Find(".add-participant-form form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find(".form-error").TextContent.ShouldBe("82,45 kg er utan 74 kg flokks"));
    }

    [Fact]
    public void ShowsNoWeightClassMessageAndKeepsValues_WhenNoClassMatchesBodyWeight()
    {
        // Arrange
        _api.PostStatus = HttpStatusCode.BadRequest;
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());

        // Act
        cut.Find("#bodyweight-input").Input("12");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role='alert']").TextContent.ShouldBe("Enginn þyngdarflokkur passar við þessa líkamsþyngd."));
        cut.Find("#bodyweight-input").GetAttribute("value").ShouldBe("12");
        cut.FindAll(".entry-row").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsSavedAttemptCountOfFullyEnteredLifters()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson", complete: true));
        _participations.Add(MakeParticipation(2, "Gunnar Gunnarsson", "gunnar"));

        // Act
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();

        // Assert
        cut.WaitForAssertion(() =>
        {
            cut.Find(".entry-count").TextContent.ShouldBe("1 af 2 fullskráðir");
            cut.Find(".entry-filter-chip").TextContent.ShouldBe("Með auða reiti (1)");
            cut.Find(".entry-filter-chip").GetAttribute("aria-pressed").ShouldBe("false");
        });
    }

    [Fact]
    public void ShowsOnlyLiftersWithEmptyFields_WhenFilterIsOn()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson", complete: true));
        _participations.Add(MakeParticipation(2, "Gunnar Gunnarsson", "gunnar"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Count.ShouldBe(2));

        // Act
        cut.Find(".entry-filter-chip").Click();

        // Assert
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Gunnar Gunnarsson"]);
        cut.Find(".entry-filter-chip").GetAttribute("aria-pressed").ShouldBe("true");
    }

    [Fact]
    public void ShowsNoBlankFieldsMessage_WhenFilterIsOnAndEveryoneIsComplete()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Jón Jónsson", "jon-jonsson", complete: true));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Count.ShouldBe(1));

        // Act
        cut.Find(".entry-filter-chip").Click();

        // Assert
        cut.Find(".entry-empty").TextContent.ShouldBe("Engir auðir reitir eru eftir.");
    }

    [Fact]
    public void KeepsLifterCompletedWhileFilterIsOnAndShowsNewLifter_UntilFilterIsTurnedOff()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Count.ShouldBe(1));
        cut.Find(".entry-filter-chip").Click();
        _participations[0] = MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", complete: true);

        // Act
        ChooseAthlete(cut, "Jón");
        cut.WaitForAssertion(() => cut.Find("#bodyweight-input").HasAttribute("disabled").ShouldBeFalse());
        cut.Find("#bodyweight-input").Input("82,5");
        cut.Find("form").Submit();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Gunnar Gunnarsson", "Jón Jónsson"]));
        cut.Find(".entry-count").TextContent.ShouldBe("1 af 2 fullskráðir");
        cut.Find(".entry-filter-chip").Click();
        cut.FindAll(".entry-athlete").Count.ShouldBe(2);
        cut.Find(".entry-filter-chip").GetAttribute("aria-pressed").ShouldBe("false");
    }

    [Fact]
    public async Task CountsLifterAsComplete_WhenTheLastEmptyFieldIsSavedOnThePage()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", attempts: CompleteAttempts().SkipLast(1)));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-count").TextContent.ShouldBe("0 af 1 fullskráðir"));

        // Act
        await CommitAsync(cut, 1, Discipline.Deadlift, 3, "110");

        // Assert
        await cut.WaitForAssertionAsync(() =>
        {
            cut.Find(".entry-count").TextContent.ShouldBe("1 af 1 fullskráðir");
            cut.Find(".entry-filter-chip").TextContent.ShouldBe("Með auða reiti (0)");
        });
        _api.AttemptWrites.ShouldBe([$"PUT /meets/1/participants/1/attempts/{(int)Discipline.Deadlift}/3"]);
    }

    [Fact]
    public async Task LeavesLifterCompletedOnThePageOutOfTheFilter_WhenFilterIsTurnedOn()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", attempts: CompleteAttempts().SkipLast(1)));
        _participations.Add(MakeParticipation(2, "Jón Jónsson", "jon-jonsson"));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.FindAll(".entry-athlete").Count.ShouldBe(2));
        await CommitAsync(cut, 1, Discipline.Deadlift, 3, "110");
        await cut.WaitForAssertionAsync(() => cut.Find(".entry-count").TextContent.ShouldBe("1 af 2 fullskráðir"));

        // Act
        await cut.Find(".entry-filter-chip").ClickAsync(new MouseEventArgs());

        // Assert
        cut.FindAll(".entry-athlete").Select(a => a.TextContent).ShouldBe(["Jón Jónsson"]);
    }

    [Fact]
    public async Task ShowsAttemptsSavedOnThePage_WhenFilterIsTurnedOnAndOff()
    {
        // Arrange
        _participations.Add(MakeParticipation(1, "Gunnar Gunnarsson", "gunnar", gender: "F"));
        _participations.Add(MakeParticipation(2, "Jón Jónsson", "jon-jonsson", complete: true));
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        await cut.WaitForAssertionAsync(() => cut.FindAll(".entry-athlete").Count.ShouldBe(2));
        await CommitAsync(cut, 1, Discipline.Squat, 1, "200");
        await cut.WaitForAssertionAsync(() => _api.AttemptWrites.Count.ShouldBe(1));

        // Act
        await cut.Find(".entry-filter-chip").ClickAsync(new MouseEventArgs());
        await cut.Find(".entry-filter-chip").ClickAsync(new MouseEventArgs());

        // Assert
        await cut.WaitForAssertionAsync(() => cut.Find($"#attempt-1-{(int)Discipline.Squat}-1").GetAttribute("value").ShouldBe("200,0"));
    }

    [Fact]
    public void OpensAddFieldsWithToggleButton()
    {
        // Arrange
        IRenderedComponent<MeetResultsEntryPage> cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find(".add-toggle"));
        cut.Find(".add-toggle").TextContent.ShouldBe("Bæta við keppanda");
        cut.Find(".add-toggle").GetAttribute("aria-expanded").ShouldBe("false");

        // Act
        cut.Find(".add-toggle").Click();

        // Assert
        cut.Find(".add-toggle").TextContent.ShouldBe("Loka");
        cut.Find(".add-toggle").GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find(".add-participant-form").ClassList.ShouldContain("is-open");
        FocusedIds().ShouldHaveSingleItem().ShouldNotBeNullOrEmpty();
    }

    public void Dispose()
    {
        _api.Dispose();
        _context.Dispose();
    }

    private static MeetParticipation MakeParticipation(
        int id,
        string athlete,
        string slug,
        bool complete = false,
        IEnumerable<MeetAttempt>? attempts = null,
        string gender = "M") =>
        new(
            ParticipationId: id,
            MeetId: 1,
            Rank: id,
            Athlete: athlete,
            AthleteSlug: slug,
            Gender: gender,
            YearOfBirth: 1990,
            AgeCategory: "Open",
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
            Attempts: attempts?.ToList() ?? (complete ? CompleteAttempts() : []))
        {
            WeightCategoryMaxWeight = 83m,
        };

    private static List<MeetAttempt> CompleteAttempts()
    {
        Discipline[] disciplines = [Discipline.Squat, Discipline.Bench, Discipline.Deadlift];

        return
        [
            .. disciplines.SelectMany(d => Enumerable.Range(1, 3).Select(r => new MeetAttempt(d, (short)r, 100m + r, true))),
        ];
    }

    private static void ChooseAthlete(IRenderedComponent<MeetResultsEntryPage> cut, string search)
    {
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input(search);
        cut.WaitForAssertion(() => cut.FindAll(AthleteOptionSelector).Count.ShouldBe(1));
        cut.Find(AthleteOptionSelector).MouseDown();
    }

    private static Task CommitAsync(IRenderedComponent<MeetResultsEntryPage> cut, int participationId, Discipline discipline, int round, string value) =>
        cut.InvokeAsync(() => cut.Find($"#attempt-{participationId}-{(int)discipline}-{round}")
            .TriggerEventAsync("onattemptcommit", new AttemptCommitEventArgs { Value = value, Good = true }));

    // The names in the list, without the mark and the birth year.
    private static List<string> OptionNames(IRenderedComponent<MeetResultsEntryPage> cut) =>
        cut.FindAll(AthleteOptionSelector)
            .Select(li => string.Concat(li.ChildNodes.Where(n => n.NodeType == NodeType.Text).Select(n => n.TextContent)).Trim())
            .ToList();

    private void OpenNewAthleteDialog(IRenderedComponent<MeetResultsEntryPage> cut, string search)
    {
        cut.WaitForAssertion(() => cut.Find("#athlete-input"));
        cut.Find("#athlete-input").Input(search);
        cut.WaitForAssertion(() => cut.Find("#create-option"));
        cut.Find("#create-option").MouseDown();
        cut.WaitForAssertion(() => DialogShown().ShouldBeTrue());
        cut.WaitForAssertion(() => cut.FindAll("#new-athlete-club option").Count.ShouldBe(3));
    }

    private bool DialogShown() =>
        _context.JSInterop.Invocations.Any(i => i.Identifier == "Kraftresults.showDialog" && (string?)i.Arguments[0] == "new-athlete");

    private List<int> FocusedAttempts() =>
        _context.JSInterop.Invocations
            .Where(i => i.Identifier == "Kraftresults.focusAttempt")
            .Select(i => (int)i.Arguments[0]!)
            .ToList();

    private List<string> FocusedIds() =>
        _context.JSInterop.Invocations
            .Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => i.Arguments[0].ShouldBeOfType<ElementReference>().Id)
            .ToList();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "HttpClient lifetime is managed by the DI container.")]
    private IRenderedComponent<MeetResultsEntryPage> RenderPage(MeetAgeGroups ageGroups = MeetAgeGroups.Juniors | MeetAgeGroups.Open | MeetAgeGroups.Masters)
    {
        _api.UseInner(new MeetDetailsPageMockHandler(_participations, ageGroups: ageGroups));
        _api.Participations = _participations;
        HttpClient httpClient = new(_api) { BaseAddress = new Uri("http://localhost") };
        _context.Services.AddSingleton(httpClient);
        _context.Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        _context.AddAuthorization().SetRoles("Admin");
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        return _context.Render<MeetResultsEntryPage>(parameters => parameters.Add(p => p.Slug, "test-meet"));
    }

    private sealed class BarApi : DelegatingHandler
    {
        private static readonly AthleteSummary[] Athletes =
        [
            new("jon-jonsson", "Jón Jónsson", 2005, "M", ["junior", "open"], 3, "Ármann", true),
            new("gunnar", "Gunnar Gunnarsson", 1990, "M", ["open"], 3, "Óþekkt félag", true),
            new("sven-svensson", "Sven Svensson", 1990, "M", ["open"], 1, "Svíþjóð", true),
            new("petur-petursson", "Pétur Pétursson", 1990, "M", ["open"], 0, null, true),
            new("orn-synisson", "Örn Sýnisson", 1998, "M", [], 2, "Ármann", true),
            new("disa-prufudottir", "Dísa Prufudóttir", null, "F", [], 2, "Ármann", true),
        ];

        private static readonly ClubOption[] Clubs = [new(1, "Ármann"), new(2, "Stjarnan")];

        public List<string> Requests { get; } = [];

        public List<decimal> PostedBodyWeights { get; } = [];

        public List<string> PostedBodies { get; } = [];

        public HttpStatusCode PostStatus { get; set; } = HttpStatusCode.Created;

        public string? PostErrorCode { get; set; }

        public List<AwaitingWeighInLifter> Awaiting { get; set; } = [];

        public List<MeetParticipation> Participations { get; set; } = [];

        public bool SearchFails { get; set; }

        public List<CreateAthleteCommand> CreatedAthletes { get; } = [];

        public List<string> AttemptWrites { get; } = [];

        public List<string> AnsweredSearches { get; } = [];

        // The reload of the table after an add fails.
        public bool ParticipationsFail { get; set; }

        // When set, the search answers this many lifters named "Keppandi 01" and on.
        public int ManyAthletes { get; set; }

        private Dictionary<string, TaskCompletionSource> SearchHolds { get; } = [];

        // The search for this text waits until the test lets it answer.
        public TaskCompletionSource HoldSearch(string search)
        {
            TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
            SearchHolds[$"search={Uri.EscapeDataString(search)}&"] = hold;
            return hold;
        }

        public void UseInner(HttpMessageHandler inner) => InnerHandler = inner;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri?.AbsolutePath ?? string.Empty;
            Requests.Add(request.RequestUri?.PathAndQuery ?? path);

            if (request.Method == HttpMethod.Post && path.Equals("/athletes", StringComparison.Ordinal))
            {
                CreateAthleteCommand created = (await request.Content!.ReadFromJsonAsync<CreateAthleteCommand>(cancellationToken))!;
                CreatedAthletes.Add(created);
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new CreateAthleteResponse(99, "gudrun-helgadottir")) };
            }

            if (path.Equals("/athletes", StringComparison.Ordinal))
            {
                if (SearchFails)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }

                string search = request.RequestUri!.Query;

                foreach (KeyValuePair<string, TaskCompletionSource> hold in SearchHolds.ToList())
                {
                    if (search.Contains(hold.Key, StringComparison.Ordinal))
                    {
                        await hold.Value.Task;
                    }
                }

                AnsweredSearches.Add(search);

                if (ManyAthletes > 0)
                {
                    return Json(Enumerable.Range(1, ManyAthletes).Select(i => new AthleteSummary($"keppandi-{i:00}", $"Keppandi {i:00}", 1990, "M", ["open"], 0, null, true)));
                }

                IEnumerable<AthleteSummary> created = CreatedAthletes.Select(c => new AthleteSummary(
                    "gudrun-helgadottir", $"{c.FirstName} {c.LastName}", c.DateOfBirth.Year, c.Gender, ["junior", "open"], 0, Clubs.First(o => o.Id == c.ClubId).Title, false));
                return Json(Athletes.Concat(created).Where(a => search.Contains(Uri.EscapeDataString(a.Name[..3]), StringComparison.OrdinalIgnoreCase)));
            }

            if (path.Equals("/countries", StringComparison.Ordinal))
            {
                return Json(new CountrySummary[] { new("ISL", "Ísland") });
            }

            if (path.Equals("/teams/options", StringComparison.Ordinal))
            {
                return Json(Clubs);
            }

            if (path.EndsWith("/nominations/awaiting-weigh-in", StringComparison.Ordinal))
            {
                return Json(Awaiting);
            }

            if (ParticipationsFail && request.Method == HttpMethod.Get && path.EndsWith("/participations", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            if (path.Contains("/attempts/", StringComparison.Ordinal))
            {
                AttemptWrites.Add($"{request.Method} {path}");
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            // The row's own reload of its lifter fails; what it saved still reaches the page.
            if (request.Method == HttpMethod.Get && path.Contains("/participations/", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/participants", StringComparison.Ordinal))
            {
                string body = await request.Content!.ReadAsStringAsync(cancellationToken);
                AddParticipantCommand command = System.Text.Json.JsonSerializer.Deserialize<AddParticipantCommand>(body, System.Text.Json.JsonSerializerOptions.Web)!;
                PostedBodies.Add(body);
                PostedBodyWeights.Add(command.BodyWeight);

                if (PostStatus == HttpStatusCode.BadRequest)
                {
                    return new HttpResponseMessage(HttpStatusCode.BadRequest)
                    {
                        Content = JsonContent.Create(new ErrorResponse("Meets.NoMatchingWeightCategory", "No class")),
                    };
                }

                if (PostStatus != HttpStatusCode.Created && PostErrorCode is not null)
                {
                    return new HttpResponseMessage(PostStatus) { Content = JsonContent.Create(new ErrorResponse(PostErrorCode, "Refused")) };
                }

                if (PostStatus != HttpStatusCode.Created)
                {
                    return new HttpResponseMessage(PostStatus);
                }

                int id = Participations.Count + 1;
                Participations.Add(MakeParticipation(id, Athletes.First(a => a.Slug == command.AthleteSlug).Name, command.AthleteSlug));
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new AddParticipantResponse(id)) };
            }

            return await base.SendAsync(request, cancellationToken);
        }

        private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
