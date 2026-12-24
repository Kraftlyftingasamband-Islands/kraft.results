using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

// A club adds its own new lifters and corrects their joining date (DOMAIN.md § Club history).
[Collection(nameof(NominationsCollection))]
public sealed class ClubAthleteTests(CollectionFixture fixture) : IAsyncDisposable
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

    private static DateOnly Today => NominationTestApi.Today;

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();

        foreach (ClaimTestUser user in _users)
        {
            user.Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Create_AddsLifterToTheClubFromTheEnteredDate()
    {
        // Arrange
        (int clubId, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        DateOnly born = KennitalaTestApi.RandomDateOfBirth();
        string kennitala = KennitalaTestApi.KennitalaFor(born);
        DateOnly joined = Today.AddYears(-1);

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, Command(kennitala, joined));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreateAthleteResponse? created = await response.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None);
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(created!.Slug)).ShouldHaveSingleItem();
        entry.ClubId.ShouldBe(clubId);
        entry.StartDate.ShouldBe(joined);
        (await KennitalaTestApi.ReadAsync(_admin, created.Slug)).ShouldBe(KennitalaTestApi.Formatted(kennitala));
        Athlete athlete = await GetAthleteAsync(created.Slug);
        athlete.DateOfBirth.ShouldBe(born);
    }

    [Fact]
    public async Task Create_ListsTheLifterAmongTheClubsLifters()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);

        // Act
        CreateAthleteResponse created = await CreateAsync(clubAdmin.Client, clubSlug, Today.AddYears(-1));

        // Assert
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);
        page.Others.ShouldContain(l => l.AthleteSlug == created.Slug);
    }

    [Fact]
    public async Task Create_MarksTheDateAsEnteredByTheClub()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        DateOnly joined = Today.AddYears(-1);

        // Act
        CreateAthleteResponse created = await CreateAsync(clubAdmin.Client, clubSlug, joined);

        // Assert
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(created.Slug)).Single();
        entry.CreatedBy.ShouldBe(clubAdmin.Command.UserName);
        entry.CreatedOn.ShouldNotBeNull();
        entry.ChangedBy.ShouldBeNull();
        ClubEnteredStartDate mark = entry.ClubEntered.ShouldNotBeNull();
        mark.EnteredBy.ShouldBe(clubAdmin.Command.UserName);
        mark.StartDate.ShouldBe(joined);
        mark.PreviousStartDate.ShouldBeNull();
    }

    [Fact]
    public async Task Create_ReturnsForbidden_ForAnotherClub()
    {
        // Arrange
        (_, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        (_, string otherClubSlug, _) = await CreateClubWithAdminAsync();
        Contracts.Athletes.CreateClubAthleteCommand command = Command(NewKennitala(), Today.AddYears(-1));

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, otherClubSlug, command);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CountAsync(command)).ShouldBe(0);
    }

    [Fact]
    public async Task Create_ReturnsForbidden_ForUserWhoIsNoClubAdmin()
    {
        // Arrange
        (_, string clubSlug, _) = await CreateClubWithAdminAsync();
        ClaimTestUser user = await CreateUserAsync();

        // Act
        HttpResponseMessage response = await PostAsync(user.Client, clubSlug, Command(NewKennitala(), Today.AddYears(-1)));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_SavesLifter_ForGlobalAdmin()
    {
        // Arrange
        (int clubId, string clubSlug, _) = await CreateClubWithAdminAsync();

        // Act
        HttpResponseMessage response = await PostAsync(_admin, clubSlug, Command(NewKennitala(), Today.AddYears(-1)));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreateAthleteResponse? created = await response.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None);
        (await GetEntriesAsync(created!.Slug)).Single().ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task Create_ReturnsConflict_WhenKennitalaBelongsToLifterInTheClub()
    {
        // Arrange
        (int clubId, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        DateOnly born = KennitalaTestApi.RandomDateOfBirth();
        string kennitala = KennitalaTestApi.KennitalaFor(born);
        string existing = await NominationTestApi.CreateLifterAsync(_admin, clubId, born, withKennitala: false);
        await KennitalaTestApi.SaveAsync(_admin, existing, kennitala);
        Contracts.Athletes.CreateClubAthleteCommand command = Command(kennitala, Today.AddYears(-1));

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, command);

        // Assert
        ErrorResponse error = await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, ErrorCodes.AthletesKennitalaInClub);
        error.Description.ShouldBe("Þessi keppandi er þegar í félaginu.");
        (await CountAsync(command)).ShouldBe(0);
    }

    [Fact]
    public async Task Create_ReturnsConflict_WhenKennitalaBelongsToLifterInAnotherClub()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        DateOnly born = KennitalaTestApi.RandomDateOfBirth();
        string kennitala = KennitalaTestApi.KennitalaFor(born);
        string existing = await NominationTestApi.CreateLifterAsync(_admin, otherClubId, born, withKennitala: false);
        await KennitalaTestApi.SaveAsync(_admin, existing, kennitala);
        Contracts.Athletes.CreateClubAthleteCommand command = Command(kennitala, Today.AddYears(-1));

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, command);

        // Assert
        ErrorResponse error = await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, ErrorCodes.AthletesKennitalaInOtherClub);
        error.Description.ShouldBe("Þessi keppandi er skráður í annað félag. Hafðu samband við KRAFT til að skrá félagaskipti.");
        (await CountAsync(command)).ShouldBe(0);
    }

    [Fact]
    public async Task Create_ReturnsConflict_WhenKennitalaBelongsToLifterWithoutClub()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        int formerClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        DateOnly born = KennitalaTestApi.RandomDateOfBirth();
        string kennitala = KennitalaTestApi.KennitalaFor(born);
        string existing = await NominationTestApi.CreateLifterAsync(_admin, formerClubId, born, withKennitala: false);
        await KennitalaTestApi.SaveAsync(_admin, existing, kennitala);
        await DeleteClubHistoryAsync(existing);

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, Command(kennitala, Today.AddYears(-1)));

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, ErrorCodes.AthletesKennitalaInOtherClub);
    }

    [Fact]
    public async Task Create_ReturnsConflict_WhenLifterWithSameNameAndDateOfBirthExists()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string digits = NewKennitala();
        Contracts.Athletes.CreateClubAthleteCommand first = Command(digits, Today.AddYears(-1));
        (await PostAsync(clubAdmin.Client, clubSlug, first)).EnsureSuccessStatusCode();
        string sameBirth = $"{digits[..6]}{(digits[6] == '9' ? '8' : '9')}{digits[7..]}";

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, first with { Kennitala = sameBirth });

        // Assert
        ErrorResponse error = await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, ErrorCodes.AthletesAlreadyExists);
        error.Description.ShouldBe("Þessi keppandi er þegar skráður. Hafðu samband við KRAFT.");
        (await CountAsync(first)).ShouldBe(1);
    }

    [Fact]
    public async Task Create_GivesTheLifterAFreeSlug_WhenAnAthleteWithTheSameNameWasBornOnAnotherDay()
    {
        // Arrange
        (int clubId, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        DateOnly born = KennitalaTestApi.RandomDateOfBirth();
        Contracts.Athletes.CreateClubAthleteCommand first = Command(KennitalaTestApi.KennitalaFor(born), Today.AddYears(-1));
        HttpResponseMessage firstResponse = await PostAsync(clubAdmin.Client, clubSlug, first);
        CreateAthleteResponse? existing = await firstResponse.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None);
        Contracts.Athletes.CreateClubAthleteCommand second = first with { Kennitala = KennitalaTestApi.KennitalaFor(born.AddDays(-1)) };

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, second);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreateAthleteResponse? created = await response.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None);
        created.ShouldNotBeNull().Slug.ShouldBe($"{existing!.Slug}-2");
        (await GetEntriesAsync(created.Slug)).ShouldHaveSingleItem().ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task Create_ReturnsBadRequest_WhenJoiningDateIsInTheFuture()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        Contracts.Athletes.CreateClubAthleteCommand command = Command(NewKennitala(), Today.AddDays(1));

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, command);

        // Assert
        ErrorResponse error = await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ClubHistoryStartDateInFuture);
        error.Description.ShouldBe("Dagsetningin má ekki vera í framtíðinni.");
        (await CountAsync(command)).ShouldBe(0);
    }

    [Fact]
    public async Task Create_ReturnsBadRequest_WhenJoiningDateIsMissing()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        Contracts.Athletes.CreateClubAthleteCommand command = Command(NewKennitala(), Today.AddYears(-1)) with { ClubStartDate = null };

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, command);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ClubHistoryStartDateRequired);
        (await CountAsync(command)).ShouldBe(0);
    }

    [Fact]
    public async Task Create_SavesFutureJoiningDate_ForGlobalAdmin()
    {
        // Arrange
        (_, string clubSlug, _) = await CreateClubWithAdminAsync();
        DateOnly joined = Today.AddDays(10);

        // Act
        HttpResponseMessage response = await PostAsync(_admin, clubSlug, Command(NewKennitala(), joined));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreateAthleteResponse? created = await response.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None);
        (await GetEntriesAsync(created!.Slug)).Single().StartDate.ShouldBe(joined);
    }

    [Fact]
    public async Task Create_DoesNotMarkTheDate_ForGlobalAdmin()
    {
        // Arrange
        (_, string clubSlug, _) = await CreateClubWithAdminAsync();

        // Act
        CreateAthleteResponse created = await CreateAsync(_admin, clubSlug, Today.AddYears(-1));

        // Assert
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(created.Slug)).Single();
        entry.ClubEntered.ShouldBeNull();
        entry.CreatedBy.ShouldNotBeNull();
    }

    [Fact]
    public async Task Create_ReturnsBadRequest_WhenKennitalaIsInvalid()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, Command("12345", Today.AddYears(-1)));

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.KennitalaInvalid);
    }

    [Fact]
    public async Task Create_ReturnsInvalidKennitala_WhenJoiningDateIsAlsoMissing()
    {
        // Arrange
        (_, string clubSlug, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();

        // Act
        HttpResponseMessage response = await PostAsync(clubAdmin.Client, clubSlug, Command("12345", clubStartDate: null));

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.KennitalaInvalid);
    }

    [Fact]
    public async Task Correct_SavesEarlierJoiningDateAndMarksIt_ForClubAdmin()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        DateOnly recorded = Today.AddDays(-10);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: recorded);
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(lifter)).Single();
        DateOnly corrected = Today.AddYears(-1);

        // Act
        HttpResponseMessage response = await CorrectAsync(clubAdmin.Client, lifter, entry.ClubHistoryEntryId, clubId, corrected);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AthleteClubHistoryEntryDetails saved = (await GetEntriesAsync(lifter)).Single();
        saved.StartDate.ShouldBe(corrected);
        saved.ChangedBy.ShouldBe(clubAdmin.Command.UserName);
        saved.ChangedOn.ShouldNotBeNull();
        ClubEnteredStartDate mark = saved.ClubEntered.ShouldNotBeNull();
        mark.EnteredBy.ShouldBe(clubAdmin.Command.UserName);
        mark.PreviousStartDate.ShouldBe(recorded);
    }

    [Fact]
    public async Task Correct_ReturnsForbidden_WhenHistoryHasMoreThanOneEntry()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        int formerClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, formerClubId, clubStartDate: Today.AddYears(-3));
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, lifter, clubId, Today.AddDays(-10))).EnsureSuccessStatusCode();
        AthleteClubHistoryEntryDetails current = (await GetEntriesAsync(lifter)).Single(e => e.ClubId == clubId);

        // Act
        HttpResponseMessage response = await CorrectAsync(clubAdmin.Client, lifter, current.ClubHistoryEntryId, clubId, Today.AddYears(-1));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetEntriesAsync(lifter)).Single(e => e.ClubId == clubId).StartDate.ShouldBe(Today.AddDays(-10));
    }

    [Fact]
    public async Task Correct_ReturnsForbidden_WhenEntryIsForAnotherClub()
    {
        // Arrange
        (_, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, otherClubId, clubStartDate: Today.AddDays(-10));
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(lifter)).Single();

        // Act
        HttpResponseMessage response = await CorrectAsync(clubAdmin.Client, lifter, entry.ClubHistoryEntryId, otherClubId, Today.AddYears(-1));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Correct_ReturnsForbidden_WhenClubIsChanged()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        int otherClubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-10));
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(lifter)).Single();

        // Act
        HttpResponseMessage response = await CorrectAsync(clubAdmin.Client, lifter, entry.ClubHistoryEntryId, otherClubId, Today.AddDays(-10));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetEntriesAsync(lifter)).Single().ClubId.ShouldBe(clubId);
    }

    [Fact]
    public async Task Correct_ReturnsForbidden_ForUserWhoIsNoClubAdmin()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser user = await CreateUserAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-10));
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(lifter)).Single();

        // Act
        HttpResponseMessage response = await CorrectAsync(user.Client, lifter, entry.ClubHistoryEntryId, clubId, Today.AddYears(-1));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Correct_ReturnsBadRequest_WhenClubEntersFutureDate()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-10));
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(lifter)).Single();

        // Act
        HttpResponseMessage response = await CorrectAsync(clubAdmin.Client, lifter, entry.ClubHistoryEntryId, clubId, Today.AddDays(1));

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ClubHistoryStartDateInFuture);
        (await GetEntriesAsync(lifter)).Single().StartDate.ShouldBe(Today.AddDays(-10));
    }

    [Fact]
    public async Task Correct_ReturnsConflictAndChangesNothing_WhenClubMovesDatePastAResult()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        DateOnly recorded = Today.AddYears(-1);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: recorded);
        int meetId = await CreatePastMeetAsync(Today.AddDays(-30));
        await AddParticipantAsync(meetId, lifter);
        int entryId = (await GetEntriesAsync(lifter)).Single().ClubHistoryEntryId;

        // Act
        HttpResponseMessage response = await CorrectAsync(clubAdmin.Client, lifter, entryId, clubId, Today.AddDays(-10));

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, ErrorCodes.ClubHistoryResultWouldLoseClub);
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(lifter)).Single();
        entry.StartDate.ShouldBe(recorded);
        entry.ClubEntered.ShouldBeNull();
    }

    [Fact]
    public async Task Correct_ClearsTheMark_WhenGlobalAdminCorrectsLater()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-10));
        int entryId = (await GetEntriesAsync(lifter)).Single().ClubHistoryEntryId;
        (await CorrectAsync(clubAdmin.Client, lifter, entryId, clubId, Today.AddYears(-1))).EnsureSuccessStatusCode();

        // Act
        HttpResponseMessage response = await CorrectAsync(_admin, lifter, entryId, clubId, Today.AddMonths(-6));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AthleteClubHistoryEntryDetails saved = (await GetEntriesAsync(lifter)).Single();
        saved.ClubEntered.ShouldBeNull();
        saved.StartDate.ShouldBe(Today.AddMonths(-6));
    }

    [Fact]
    public async Task ClubPage_OffersCorrection_ForLifterRefusedForTimeInTheClub()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: Today.AddDays(-10));
        AthleteClubHistoryEntryDetails entry = (await GetEntriesAsync(lifter)).Single();

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.Refusals.ShouldContain(ErrorCodes.NominationsMembershipTooShort);
        CorrectableClubHistoryEntry correctable = row.CorrectableEntry.ShouldNotBeNull();
        correctable.ClubHistoryEntryId.ShouldBe(entry.ClubHistoryEntryId);
        correctable.ClubId.ShouldBe(clubId);
        correctable.StartDate.ShouldBe(Today.AddDays(-10));
    }

    [Fact]
    public async Task ClubPage_OffersNoCorrection_WhenHistoryHasMoreThanOneEntry()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        int formerClubId = await ClubAdminTestApi.CreateClubAsync(_admin, countryCode: "NOR");
        string meet = await NominationTestApi.CreateMeetAsync(_admin, isChampionship: true);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, formerClubId, clubStartDate: Today.AddYears(-3));
        (await AthleteClaimTestApi.AddClubHistoryEntryAsync(_admin, lifter, clubId, Today.AddDays(-10))).EnsureSuccessStatusCode();

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        ClubLifter row = page.Others.Single(l => l.AthleteSlug == lifter);
        row.Refusals.ShouldContain(ErrorCodes.NominationsMembershipTooShort);
        row.CorrectableEntry.ShouldBeNull();
    }

    [Fact]
    public async Task ClubPage_OffersNoCorrection_ForLifterWhoPassesTheTimeRule()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);

        // Act
        MeetNominations page = await NominationTestApi.ReadAsync(clubAdmin.Client, meet);

        // Assert
        page.Others.Single(l => l.AthleteSlug == lifter).CorrectableEntry.ShouldBeNull();
    }

    [Fact]
    public async Task AllRegistrations_ShowsTheClubsDateAndTheEarlierOne()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        DateOnly recorded = Today.AddDays(-10);
        DateOnly corrected = Today.AddYears(-1);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId, clubStartDate: recorded);
        int entryId = (await GetEntriesAsync(lifter)).Single().ClubHistoryEntryId;
        (await CorrectAsync(clubAdmin.Client, lifter, entryId, clubId, corrected)).EnsureSuccessStatusCode();
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        AllMeetNominations all = await NominationTestApi.ReadAllAsync(_admin, meet);

        // Assert
        ClubEnteredStartDate mark = all.Registered.Single(r => r.AthleteSlug == lifter).ClubEntered.ShouldNotBeNull();
        mark.StartDate.ShouldBe(corrected);
        mark.PreviousStartDate.ShouldBe(recorded);
        mark.EnteredBy.ShouldBe(clubAdmin.Command.UserName);
    }

    [Fact]
    public async Task AllRegistrations_ShowsNoMark_WhenKraftEnteredTheDate()
    {
        // Arrange
        (int clubId, _, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        await NominationTestApi.RegisterAsync(clubAdmin.Client, meet, lifter);

        // Act
        AllMeetNominations all = await NominationTestApi.ReadAllAsync(_admin, meet);

        // Assert
        all.Registered.Single(r => r.AthleteSlug == lifter).ClubEntered.ShouldBeNull();
    }

    private static string NewKennitala() => KennitalaTestApi.KennitalaFor(KennitalaTestApi.RandomDateOfBirth());

    private static Contracts.Athletes.CreateClubAthleteCommand Command(string kennitala, DateOnly? clubStartDate) =>
        new(kennitala, "Nanna", $"Nýliðadóttir{Guid.NewGuid():N}"[..24], "f", "ISL", clubStartDate);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string clubSlug, Contracts.Athletes.CreateClubAthleteCommand command) =>
        client.PostAsJsonAsync($"/teams/{clubSlug}/athletes", command, CancellationToken.None);

    private static Task<HttpResponseMessage> CorrectAsync(HttpClient client, string slug, int entryId, int clubId, DateOnly startDate) =>
        client.PutAsJsonAsync(
            $"/athletes/{slug}/clubhistory/{entryId}",
            new CorrectClubHistoryEntryCommand(clubId, startDate),
            CancellationToken.None);

    private static async Task<ErrorResponse> ShouldBeErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull().Code.ShouldBe(code);
        return error;
    }

    private static async Task<CreateAthleteResponse> CreateAsync(HttpClient client, string clubSlug, DateOnly joined)
    {
        HttpResponseMessage response = await PostAsync(client, clubSlug, Command(NewKennitala(), joined));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreateAthleteResponse>(CancellationToken.None))!;
    }

    private async Task<int> CreatePastMeetAsync(DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder().WithStartDate(startDate).Build();
        HttpResponseMessage response = await _admin.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        string slug = response.Headers.Location!.ToString().TrimStart('/');
        MeetDetails? details = await _admin.GetFromJsonAsync<MeetDetails>($"/meets/{slug}", CancellationToken.None);
        return details!.MeetId;
    }

    private async Task AddParticipantAsync(int meetId, string athleteSlug)
    {
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(82.5m)
            .Build();
        HttpResponseMessage response = await _admin.PostAsJsonAsync($"/meets/{meetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private async Task<List<AthleteClubHistoryEntryDetails>> GetEntriesAsync(string slug) =>
        (await _admin.GetFromJsonAsync<List<AthleteClubHistoryEntryDetails>>(
            $"/athletes/{slug}/clubhistory/entries",
            CancellationToken.None))!;

    private async Task<Athlete> GetAthleteAsync(string slug)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<Athlete>().AsNoTracking().SingleAsync(a => a.Slug == slug, CancellationToken.None);
    }

    private async Task<int> CountAsync(Contracts.Athletes.CreateClubAthleteCommand command)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<Athlete>()
            .CountAsync(a => a.Firstname == command.FirstName && a.Lastname == command.LastName, CancellationToken.None);
    }

    // Only athletes registered before a club was required have no history; no endpoint removes the last entry.
    private async Task DeleteClubHistoryAsync(string slug)
    {
        int athleteId = await AthleteClaimTestApi.GetAthleteIdAsync(fixture, slug);
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        await dbContext.Database.ExecuteSqlAsync($"DELETE FROM dbo.ClubHistory WHERE AthleteId = {athleteId}", CancellationToken.None);
    }

    private async Task<(int ClubId, string ClubSlug, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);

        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        string clubSlug = await dbContext.Set<Club>().Where(c => c.ClubId == clubId).Select(c => c.Slug).SingleAsync(CancellationToken.None);

        return (clubId, clubSlug, clubAdmin);
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }
}
