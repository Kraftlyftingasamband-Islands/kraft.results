using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Clubs;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.ClubHistory;

// A result stores the club its athlete's history gives on the meet date (DOMAIN.md § Club history).
[Collection(nameof(MeetsCollection))]
public sealed class ResultClubTests(CollectionFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly Joined = new(2020, 1, 1);
    private static readonly DateOnly Switched = new(2022, 3, 1);

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly HttpClient _nonAdminHttpClient = fixture.CreateNonAdminAuthorizedHttpClient();
    private readonly HttpClient _unauthorizedHttpClient = fixture.Factory!.CreateClient();
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _athleteSlugs = [];
    private readonly List<string> _clubSlugs = [];

    private int _clubA;
    private int _clubB;

    public async ValueTask InitializeAsync()
    {
        _clubA = (await CreateClubAsync()).ClubId;
        _clubB = (await CreateClubAsync()).ClubId;
    }

    public async ValueTask DisposeAsync()
    {
        foreach ((int meetId, int participationId) in Enumerable.Reverse(_participations))
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        foreach (string slug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        foreach (string slug in _clubSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"/teams/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
        _nonAdminHttpClient.Dispose();
        _unauthorizedHttpClient.Dispose();
    }

    [Fact]
    public async Task AddingLifter_StoresNewClub_AtMeetOnTheSwitchDate()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(Switched);

        // Act
        int participationId = await AddLifterAsync(meetId, athlete);

        // Assert
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task AddingLifter_StoresOldClub_AtMeetTheDayBeforeTheSwitch()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(Switched.AddDays(-1));

        // Act
        int participationId = await AddLifterAsync(meetId, athlete);

        // Assert
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubA);
    }

    [Fact]
    public async Task AddingLifter_StoresNoClub_AtMeetBeforeTheFirstEntry()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(Joined.AddDays(-1));

        // Act
        int participationId = await AddLifterAsync(meetId, athlete);

        // Assert
        (await ClubOfAsync(meetId, participationId)).ShouldBeNull();
    }

    [Fact]
    public async Task AddingLifter_StoresClub_AtInternationalMeet()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(Switched, international: true);

        // Act
        int participationId = await AddLifterAsync(meetId, athlete);

        // Assert
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task AddingEntry_SetsClubOnResultsFromItsDate_AndChangesNoEarlierResult()
    {
        // Arrange
        string athlete = await CreateAthleteAsync(_clubA, Joined);
        (int earlierMeetId, _) = await CreateMeetAsync(new DateOnly(2021, 5, 1));
        (int laterMeetId, _) = await CreateMeetAsync(new DateOnly(2022, 5, 1));
        int earlier = await AddLifterAsync(earlierMeetId, athlete);
        int later = await AddLifterAsync(laterMeetId, athlete);

        // Act
        HttpResponseMessage response = await AddEntryAsync(athlete, _clubB, Switched);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ClubOfAsync(earlierMeetId, earlier)).ShouldBe(_clubA);
        (await ClubOfAsync(laterMeetId, later)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task AddingEntry_ChangesNoResultOutsideItsPeriod_EvenWhenItsClubDiffersFromTheHistory()
    {
        // Arrange — moving the meet before the first entry keeps its stored club, which the history no longer gives
        string athlete = await CreateAthleteAsync(_clubA, Joined);
        (int movedMeetId, string movedMeetSlug) = await CreateMeetAsync(new DateOnly(2021, 5, 1));
        int moved = await AddLifterAsync(movedMeetId, athlete);
        await ChangeMeetDateAsync(movedMeetSlug, new DateOnly(2019, 5, 1));

        // Act
        HttpResponseMessage response = await AddEntryAsync(athlete, _clubB, Switched);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ClubOfAsync(movedMeetId, moved)).ShouldBe(_clubA);
    }

    [Fact]
    public async Task CorrectingEntry_SetsClubOnResultsInTheMovedPeriod()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2021, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);
        int switchEntryId = await EntryIdAsync(athlete, Switched);

        // Act
        HttpResponseMessage response = await CorrectEntryAsync(athlete, switchEntryId, _clubB, new DateOnly(2021, 1, 1));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task RemovingEntry_GivesItsResultsThePreviousClub()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2022, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);
        int switchEntryId = await EntryIdAsync(athlete, Switched);

        // Act
        HttpResponseMessage response = await RemoveEntryAsync(athlete, switchEntryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubA);
    }

    [Fact]
    public async Task RemovingOldestEntry_ReturnsConflictAndChangesNothing_WhenAResultWouldLoseItsClub()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2021, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);
        int oldestEntryId = await EntryIdAsync(athlete, Joined);

        // Act
        HttpResponseMessage response = await RemoveEntryAsync(athlete, oldestEntryId);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryResultWouldLoseClub);
        (await ClubHistorySeeding.GetEntriesAsync(_authorizedHttpClient, athlete)).Count.ShouldBe(2);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubA);
    }

    [Fact]
    public async Task CorrectingOldestEntryToALaterDate_ReturnsConflictAndChangesNothing_WhenAResultWouldLoseItsClub()
    {
        // Arrange
        string athlete = await CreateAthleteAsync(_clubA, Joined);
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2021, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);
        int oldestEntryId = await EntryIdAsync(athlete, Joined);

        // Act
        HttpResponseMessage response = await CorrectEntryAsync(athlete, oldestEntryId, _clubA, new DateOnly(2022, 1, 1));

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryResultWouldLoseClub);
        (await ClubHistorySeeding.GetEntriesAsync(_authorizedHttpClient, athlete)).ShouldHaveSingleItem().StartDate.ShouldBe(Joined);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubA);
    }

    [Fact]
    public async Task RemovingOldestEntry_Succeeds_WhenNoResultDependsOnIt()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2022, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);
        int oldestEntryId = await EntryIdAsync(athlete, Joined);

        // Act
        HttpResponseMessage response = await RemoveEntryAsync(athlete, oldestEntryId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task AddPreview_CountsTheResultsSavingChanges_AndChangesNothing()
    {
        // Arrange
        string athlete = await CreateAthleteAsync(_clubA, Joined);
        (int earlierMeetId, _) = await CreateMeetAsync(new DateOnly(2021, 5, 1));
        (int laterMeetId, _) = await CreateMeetAsync(new DateOnly(2022, 5, 1));
        await AddLifterAsync(earlierMeetId, athlete);
        int later = await AddLifterAsync(laterMeetId, athlete);

        // Act
        ClubHistoryChangePreview preview = await GetPreviewAsync($"/athletes/{athlete}/clubhistory/preview?clubId={_clubB}&startDate={Iso(Switched)}");

        // Assert
        preview.ChangedResultCount.ShouldBe(1);
        (await ClubHistorySeeding.GetEntriesAsync(_authorizedHttpClient, athlete)).ShouldHaveSingleItem();
        (await ClubOfAsync(laterMeetId, later)).ShouldBe(_clubA);
        (await AddEntryAsync(athlete, _clubB, Switched)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ClubOfAsync(laterMeetId, later)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task AddPreview_ReturnsConflict_WhenASecondSwitchInTheYearHasNoExemption()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        string path = $"/athletes/{athlete}/clubhistory/preview?clubId={_clubA}&startDate={Iso(Switched.AddMonths(3))}";

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(new Uri(path, UriKind.Relative), CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryOneSwitchPerYear);
    }

    [Fact]
    public async Task AddPreview_CountsResults_WhenTheExemptionIsGiven()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();

        // Act
        ClubHistoryChangePreview preview = await GetPreviewAsync(
            $"/athletes/{athlete}/clubhistory/preview?clubId={_clubA}&startDate={Iso(Switched.AddMonths(3))}&hasBoardExemption=true");

        // Assert
        preview.ChangedResultCount.ShouldBe(0);
    }

    [Fact]
    public async Task CorrectPreview_CountsTheResultsSavingChanges_AndChangesNothing()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2021, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);
        int switchEntryId = await EntryIdAsync(athlete, Switched);
        DateOnly corrected = new(2021, 1, 1);

        // Act
        ClubHistoryChangePreview preview = await GetPreviewAsync(
            $"/athletes/{athlete}/clubhistory/{switchEntryId}/preview?clubId={_clubB}&startDate={Iso(corrected)}");

        // Assert
        preview.ChangedResultCount.ShouldBe(1);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubA);
        (await CorrectEntryAsync(athlete, switchEntryId, _clubB, corrected)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task CorrectPreview_ReturnsNotFound_WhenEntryIsUnknown()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(
            new Uri($"/athletes/{athlete}/clubhistory/{int.MaxValue}/preview?clubId={_clubB}&startDate={Iso(Switched)}", UriKind.Relative),
            CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemovalPreview_CountsTheResultsSavingChanges_AndChangesNothing()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2022, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);
        int switchEntryId = await EntryIdAsync(athlete, Switched);

        // Act
        ClubHistoryChangePreview preview = await GetPreviewAsync($"/athletes/{athlete}/clubhistory/{switchEntryId}/removal-preview");

        // Assert
        preview.ChangedResultCount.ShouldBe(1);
        (await ClubHistorySeeding.GetEntriesAsync(_authorizedHttpClient, athlete)).Count.ShouldBe(2);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubB);
        (await RemoveEntryAsync(athlete, switchEntryId)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubA);
    }

    [Fact]
    public async Task RemovalPreview_ReturnsConflict_WhenAResultWouldLoseItsClub()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, _) = await CreateMeetAsync(new DateOnly(2021, 6, 1));
        await AddLifterAsync(meetId, athlete);
        int oldestEntryId = await EntryIdAsync(athlete, Joined);

        // Act
        HttpResponseMessage response = await _authorizedHttpClient.GetAsync(
            new Uri($"/athletes/{athlete}/clubhistory/{oldestEntryId}/removal-preview", UriKind.Relative),
            CancellationToken.None);

        // Assert
        await ShouldBeConflictAsync(response, ErrorCodes.ClubHistoryResultWouldLoseClub);
    }

    [Theory]
    [InlineData("/athletes/any/clubhistory/preview?clubId=1&startDate=2022-03-01")]
    [InlineData("/athletes/any/clubhistory/1/preview?clubId=1&startDate=2022-03-01")]
    [InlineData("/athletes/any/clubhistory/1/removal-preview")]
    public async Task Previews_ReturnUnauthorized_WhenNotAuthenticated(string path)
    {
        // Act
        HttpResponseMessage response = await _unauthorizedHttpClient.GetAsync(new Uri(path, UriKind.Relative), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/athletes/any/clubhistory/preview?clubId=1&startDate=2022-03-01")]
    [InlineData("/athletes/any/clubhistory/1/preview?clubId=1&startDate=2022-03-01")]
    [InlineData("/athletes/any/clubhistory/1/removal-preview")]
    public async Task Previews_ReturnForbidden_WhenNotAdmin(string path)
    {
        // Act
        HttpResponseMessage response = await _nonAdminHttpClient.GetAsync(new Uri(path, UriKind.Relative), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangingMeetDate_SetsClubFromTheHistoryOnTheNewDate()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, string meetSlug) = await CreateMeetAsync(new DateOnly(2021, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);

        // Act
        await ChangeMeetDateAsync(meetSlug, new DateOnly(2022, 6, 1));

        // Assert
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubB);
    }

    [Fact]
    public async Task ChangingMeetDate_KeepsStoredClub_WhereTheHistoryGivesNone()
    {
        // Arrange
        string athlete = await CreateSwitchedAthleteAsync();
        (int meetId, string meetSlug) = await CreateMeetAsync(new DateOnly(2021, 6, 1));
        int participationId = await AddLifterAsync(meetId, athlete);

        // Act
        await ChangeMeetDateAsync(meetSlug, Joined.AddYears(-1));

        // Assert
        (await ClubOfAsync(meetId, participationId)).ShouldBe(_clubA);
    }

    [Fact]
    public async Task SearchingAthletes_ReturnsClubOnTheMeetDate()
    {
        // Arrange
        (string athlete, string firstName) = await CreateSwitchedAthleteWithNameAsync();

        // Act
        List<AthleteSummary>? athletes = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(
            $"/athletes?search={firstName}&meetDate=2021-06-01", CancellationToken.None);

        // Assert
        athletes.ShouldNotBeNull().Single(a => a.Slug == athlete).Club.ShouldBe(await ClubTitleAsync(_clubA));
    }

    [Fact]
    public async Task SearchingAthletes_ReturnsCurrentClub_WithoutMeetDate()
    {
        // Arrange
        (string athlete, string firstName) = await CreateSwitchedAthleteWithNameAsync();

        // Act
        List<AthleteSummary>? athletes = await _authorizedHttpClient.GetFromJsonAsync<List<AthleteSummary>>(
            $"/athletes?search={firstName}", CancellationToken.None);

        // Assert
        athletes.ShouldNotBeNull().Single(a => a.Slug == athlete).Club.ShouldBe(await ClubTitleAsync(_clubB));
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task ShouldBeConflictAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull().Code.ShouldBe(code);
    }

    private async Task<string?> ClubTitleAsync(int clubId) =>
        (await fixture.SqlQueryAsync<string>($"SELECT Title AS Value FROM Teams WHERE TeamId = {clubId}")).Single();

    private async Task<(int ClubId, string Slug)> CreateClubAsync()
    {
        CreateClubCommand command = new CreateClubCommandBuilder().Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/teams", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create(command.Title);
        _clubSlugs.Add(slug);
        return (int.Parse(response.Headers.Location!.ToString().TrimStart('/'), CultureInfo.InvariantCulture), slug);
    }

    private async Task<string> CreateSwitchedAthleteAsync() => (await CreateSwitchedAthleteWithNameAsync()).Slug;

    private async Task<(string Slug, string FirstName)> CreateSwitchedAthleteWithNameAsync()
    {
        (string slug, string firstName) = await CreateAthleteWithNameAsync(_clubA, Joined);
        (await AddEntryAsync(slug, _clubB, Switched)).EnsureSuccessStatusCode();
        return (slug, firstName);
    }

    private async Task<string> CreateAthleteAsync(int clubId, DateOnly joined) => (await CreateAthleteWithNameAsync(clubId, joined)).Slug;

    private async Task<(string Slug, string FirstName)> CreateAthleteWithNameAsync(int clubId, DateOnly joined)
    {
        CreateAthleteCommand command = new CreateAthleteCommandBuilder()
            .WithClubId(clubId)
            .WithClubStartDate(joined)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = Slug.Create($"{command.FirstName} {command.LastName}");
        _athleteSlugs.Add(slug);
        return (slug, command.FirstName);
    }

    private async Task<(int MeetId, string Slug)> CreateMeetAsync(DateOnly startDate, bool international = false)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(startDate)
            .WithIsInternational(international)
            .WithShowTeamPoints(!international)
            .Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);
        MeetDetails? details = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return (details!.MeetId, slug);
    }

    private async Task ChangeMeetDateAsync(string meetSlug, DateOnly startDate)
    {
        MeetDetails? meet = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None);
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle(meet!.Title)
            .WithStartDate(startDate)
            .Build();
        HttpResponseMessage response = await _authorizedHttpClient.PutAsJsonAsync($"/meets/{meetSlug}", command, CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<int> AddLifterAsync(int meetId, string athleteSlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(82.5m)
            .Build();
        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync($"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        AddParticipantResponse? result = await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None);
        _participations.Add((meetId, result!.ParticipationId));
        return result.ParticipationId;
    }

    private async Task<int?> ClubOfAsync(int meetId, int participationId)
    {
        MeetParticipation? participation = await _authorizedHttpClient.GetFromJsonAsync<MeetParticipation>(
            $"/meets/{meetId}/participations/{participationId}", CancellationToken.None);
        return participation.ShouldNotBeNull().ClubId;
    }

    private async Task<int> EntryIdAsync(string athleteSlug, DateOnly startDate) =>
        (await ClubHistorySeeding.GetEntriesAsync(_authorizedHttpClient, athleteSlug)).Single(e => e.StartDate == startDate).ClubHistoryEntryId;

    private async Task<ClubHistoryChangePreview> GetPreviewAsync(string path)
    {
        ClubHistoryChangePreview? preview = await _authorizedHttpClient.GetFromJsonAsync<ClubHistoryChangePreview>(path, CancellationToken.None);
        return preview.ShouldNotBeNull();
    }

    private Task<HttpResponseMessage> AddEntryAsync(string athleteSlug, int clubId, DateOnly startDate) =>
        _authorizedHttpClient.PostAsJsonAsync(
            $"/athletes/{athleteSlug}/clubhistory",
            new AddClubHistoryEntryCommand(clubId, startDate, HasBoardExemption: false),
            CancellationToken.None);

    private Task<HttpResponseMessage> CorrectEntryAsync(string athleteSlug, int entryId, int clubId, DateOnly startDate) =>
        _authorizedHttpClient.PutAsJsonAsync(
            $"/athletes/{athleteSlug}/clubhistory/{entryId}",
            new CorrectClubHistoryEntryCommand(clubId, startDate),
            CancellationToken.None);

    private Task<HttpResponseMessage> RemoveEntryAsync(string athleteSlug, int entryId) =>
        _authorizedHttpClient.DeleteAsync($"/athletes/{athleteSlug}/clubhistory/{entryId}", CancellationToken.None);
}
