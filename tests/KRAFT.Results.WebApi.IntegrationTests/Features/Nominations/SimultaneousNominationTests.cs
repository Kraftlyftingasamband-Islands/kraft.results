using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

// Registrations, requests and approvals sent within the same moment take turns instead of deadlocking.
[Collection(nameof(NominationsCollection))]
public sealed class SimultaneousNominationTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const int Lifters = 5;

    private const int Meets = 3;

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<ClaimTestUser> _users = [];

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
    public async Task ClubAdmin_RegistersDifferentLiftersAtOnce_RegistersEveryLifterOnce()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        List<string> lifters = [];

        for (int i = 0; i < Lifters; i++)
        {
            lifters.Add(await NominationTestApi.CreateLifterAsync(_admin, clubId));
        }

        for (int m = 0; m < Meets; m++)
        {
            string meet = await NominationTestApi.CreateMeetAsync(_admin);
            List<(string Lifter, int WeightCategoryId)> registrations = [];

            foreach (string lifter in lifters)
            {
                registrations.Add((lifter, await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter)));
            }

            // Act
            HttpResponseMessage[] responses = await Task.WhenAll(registrations.Select(r =>
                NominationTestApi.PostAsync(clubAdmin.Client, meet, r.Lifter, "open", r.WeightCategoryId)));

            // Assert
            await ShouldAllBeAsync(responses, HttpStatusCode.Created);
            List<StoredNomination> stored = await NominationTestApi.GetStoredNominationsAsync(fixture, meet);
            stored.Select(s => s.AthleteSlug).ShouldBe(lifters, ignoreOrder: true);
            stored.ShouldAllBe(s => s.Nomination.IsActive && s.Nomination.RequestedOn == null);
        }
    }

    [Fact]
    public async Task Lifters_RequestAtOnce_StoresEveryRequestOnce()
    {
        // Arrange
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        List<(ClaimTestUser User, string Athlete)> lifters = [];

        for (int i = 0; i < Lifters; i++)
        {
            lifters.Add(await CreateLinkedLifterAsync(clubId));
        }

        for (int m = 0; m < Meets; m++)
        {
            string meet = await NominationTestApi.CreateMeetAsync(_admin);
            List<(HttpClient Client, int WeightCategoryId)> requests = [];

            foreach ((ClaimTestUser user, string athlete) in lifters)
            {
                requests.Add((user.Client, await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete)));
            }

            // Act
            HttpResponseMessage[] responses = await Task.WhenAll(requests.Select(r =>
                NominationTestApi.PostRequestAsync(r.Client, meet, "open", r.WeightCategoryId)));

            // Assert
            await ShouldAllBeAsync(responses, HttpStatusCode.Created);
            List<StoredNomination> stored = await NominationTestApi.GetStoredNominationsAsync(fixture, meet);
            stored.Select(s => s.AthleteSlug).ShouldBe(lifters.Select(l => l.Athlete), ignoreOrder: true);
            stored.ShouldAllBe(s => s.Nomination.IsUnansweredRequest);
        }
    }

    [Fact]
    public async Task ClubAdmin_ApprovesRequestsAtOnce_RegistersEveryLifterOnce()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        List<(ClaimTestUser User, string Athlete)> lifters = [];

        for (int i = 0; i < Lifters; i++)
        {
            lifters.Add(await CreateLinkedLifterAsync(clubId));
        }

        for (int m = 0; m < Meets; m++)
        {
            string meet = await NominationTestApi.CreateMeetAsync(_admin);
            List<(int NominationId, int WeightCategoryId)> requests = [];

            foreach ((ClaimTestUser user, string athlete) in lifters)
            {
                int weightCategoryId = await NominationTestApi.AdminOfferedWeightCategoryIdAsync(_admin, meet, athlete);
                HttpResponseMessage requested = await NominationTestApi.PostRequestAsync(user.Client, meet, "open", weightCategoryId);
                requested.StatusCode.ShouldBe(HttpStatusCode.Created);
                CreatedNomination created = (await requested.Content.ReadFromJsonAsync<CreatedNomination>(CancellationToken.None))!;
                requests.Add((created.NominationId, weightCategoryId));
            }

            // Act
            HttpResponseMessage[] responses = await Task.WhenAll(requests.Select(r =>
                NominationTestApi.ApproveAsync(clubAdmin.Client, meet, r.NominationId, r.WeightCategoryId)));

            // Assert
            await ShouldAllBeAsync(responses, HttpStatusCode.NoContent);
            List<StoredNomination> stored = await NominationTestApi.GetStoredNominationsAsync(fixture, meet);
            stored.Select(s => s.AthleteSlug).ShouldBe(lifters.Select(l => l.Athlete), ignoreOrder: true);
            stored.ShouldAllBe(s => s.Nomination.IsActive && s.Nomination.ApprovedOn != null);
        }
    }

    [Fact]
    public async Task ClubAdmin_RegistersSameLifterTwiceAtOnce_RegistersOnceAndRefusesTheOther()
    {
        // Arrange
        (int clubId, ClaimTestUser clubAdmin) = await CreateClubWithAdminAsync();
        string lifter = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        string meet = await NominationTestApi.CreateMeetAsync(_admin);
        int weightCategoryId = await NominationTestApi.OfferedWeightCategoryIdAsync(clubAdmin.Client, meet, lifter);

        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(
            NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId),
            NominationTestApi.PostAsync(clubAdmin.Client, meet, lifter, "open", weightCategoryId));

        // Assert
        responses.Select(r => r.StatusCode).ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
        HttpResponseMessage refused = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        (await AthleteClaimTestApi.ReadErrorCodeAsync(refused)).ShouldBe(ErrorCodes.NominationsAlreadyRegistered);
        (await NominationTestApi.GetStoredNominationsAsync(fixture, meet)).ShouldHaveSingleItem().AthleteSlug.ShouldBe(lifter);
    }

    // Names each refused answer's error code, so a failure shows which conflict the server gave.
    private static async Task ShouldAllBeAsync(HttpResponseMessage[] responses, HttpStatusCode expected)
    {
        List<string> unexpected = [];

        foreach (HttpResponseMessage response in responses.Where(r => r.StatusCode != expected))
        {
            unexpected.Add($"{(int)response.StatusCode} {await AthleteClaimTestApi.ReadErrorCodeAsync(response)}");
        }

        unexpected.ShouldBeEmpty();
    }

    private async Task<(ClaimTestUser User, string Athlete)> CreateLinkedLifterAsync(int clubId)
    {
        string athlete = await NominationTestApi.CreateLifterAsync(_admin, clubId);
        ClaimTestUser user = await CreateUserAsync();
        await AthleteClaimTestApi.LinkAsync(_admin, user, athlete);
        return (user, athlete);
    }

    private async Task<(int ClubId, ClaimTestUser ClubAdmin)> CreateClubWithAdminAsync()
    {
        int clubId = await ClubAdminTestApi.CreateClubAsync(_admin);
        ClaimTestUser clubAdmin = await CreateUserAsync();
        await ClubAdminTestApi.AppointAsync(_admin, clubAdmin.UserId, clubId);
        return (clubId, clubAdmin);
    }

    private async Task<ClaimTestUser> CreateUserAsync()
    {
        ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
        _users.Add(user);
        return user;
    }
}
