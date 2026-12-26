using System.Net.Http.Headers;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Claims;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;

internal static class AthleteClaimTestApi
{
    internal static async Task<string> CreateAthleteAsync(HttpClient adminClient, DateOnly? dateOfBirth = null, int? clubId = null, DateOnly? clubStartDate = null, string? firstName = null, string? lastName = null)
    {
        CreateAthleteCommandBuilder builder = new();

        if (lastName is not null)
        {
            builder.WithLastName(lastName);
        }

        if (firstName is not null)
        {
            builder.WithFirstName(firstName);
        }

        if (clubId is not null)
        {
            builder.WithClubId(clubId).WithClubStartDate(clubStartDate);
        }

        if (dateOfBirth is not null)
        {
            builder.WithDateOfBirth(dateOfBirth.Value);
        }

        CreateAthleteCommand command = builder.Build();
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/athletes", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        List<AthleteSummary>? athletes = await adminClient.GetFromJsonAsync<List<AthleteSummary>>("/athletes", CancellationToken.None);
        return athletes!.First(a => a.Name == $"{command.FirstName} {command.LastName}").Slug!;
    }

    internal static async Task<string> GetAthleteNameAsync(HttpClient client, string slug)
    {
        AthleteDetails? athlete = await client.GetFromJsonAsync<AthleteDetails>($"/athletes/{slug}", CancellationToken.None);
        return athlete!.Name;
    }

    // Signs in through the real login endpoint, so the caller is the created user and not a global admin.
    internal static async Task<ClaimTestUser> CreateSignedInUserAsync(CollectionFixture fixture, HttpClient adminClient)
    {
        CreateUserCommand command = new CreateUserCommandBuilder().Build();
        HttpResponseMessage created = await adminClient.PostAsJsonAsync("/users", command, CancellationToken.None);
        created.EnsureSuccessStatusCode();

        List<UserSummary>? users = await adminClient.GetFromJsonAsync<List<UserSummary>>("/users", CancellationToken.None);
        int userId = users!.First(u => u.Email == command.Email).UserId;

        HttpClient client = fixture.Factory!.CreateClient();
        HttpResponseMessage login = await client.PostAsJsonAsync(
            "/users/login", new LoginCommand(command.UserName, command.Password), CancellationToken.None);
        login.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);

        return new ClaimTestUser(userId, command, client);
    }

    // Registers through the open registration endpoint, so the account is self-registered and signed in as itself.
    internal static async Task<HttpClient> RegisterSignedInUserAsync(CollectionFixture fixture)
    {
        HttpClient client = fixture.Factory!.CreateClient();
        HttpResponseMessage registered = await client.PostAsJsonAsync(
            "/users/register", new RegisterUserCommandBuilder().Build(), CancellationToken.None);
        registered.EnsureSuccessStatusCode();
        AuthenticatedResponse? token = await registered.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        return client;
    }

    internal static Task<AthleteClaimState?> GetStateAsync(HttpClient client, string slug) =>
        client.GetFromJsonAsync<AthleteClaimState>($"/athletes/{slug}/claim", CancellationToken.None);

    internal static Task<HttpResponseMessage> RequestAsync(HttpClient client, string slug) =>
        client.PostAsync($"/athletes/{slug}/claims", null, CancellationToken.None);

    internal static async Task<int> RequestClaimAsync(HttpClient client, string slug)
    {
        HttpResponseMessage response = await RequestAsync(client, slug);
        response.EnsureSuccessStatusCode();
        AthleteClaimState? state = await response.Content.ReadFromJsonAsync<AthleteClaimState>(CancellationToken.None);
        return state!.ClaimId!.Value;
    }

    internal static Task<HttpResponseMessage> AddClubHistoryEntryAsync(HttpClient adminClient, string slug, int clubId, DateOnly startDate) =>
        adminClient.PostAsJsonAsync(
            $"/athletes/{slug}/clubhistory",
            new AddClubHistoryEntryCommand(clubId, startDate, HasBoardExemption: true),
            CancellationToken.None);

    internal static Task<HttpResponseMessage> PostAsync(HttpClient client, string path) =>
        client.PostAsync(path, null, CancellationToken.None);

    internal static async Task ApproveAsync(HttpClient adminClient, int claimId)
    {
        HttpResponseMessage response = await PostAsync(adminClient, $"/claims/{claimId}/approve");
        response.EnsureSuccessStatusCode();
    }

    internal static async Task<int> LinkAsync(HttpClient adminClient, ClaimTestUser user, string slug)
    {
        int claimId = await RequestClaimAsync(user.Client, slug);
        await ApproveAsync(adminClient, claimId);
        return claimId;
    }

    internal static async Task<IReadOnlyList<WaitingAthleteClaim>> GetWaitingAsync(HttpClient adminClient) =>
        (await adminClient.GetFromJsonAsync<List<WaitingAthleteClaim>>("/claims/waiting", CancellationToken.None))!;

    internal static async Task<PagedResponse<AnsweredAthleteClaim>> GetAnsweredAsync(HttpClient adminClient, int page = 1) =>
        (await adminClient.GetFromJsonAsync<PagedResponse<AnsweredAthleteClaim>>($"/claims/answered?page={page}", CancellationToken.None))!;

    internal static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        return error?.Code;
    }

    internal static async Task<AthleteClaim> GetClaimAsync(CollectionFixture fixture, int claimId)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<AthleteClaim>()
            .AsNoTracking()
            .SingleAsync(c => c.AthleteClaimId == claimId, CancellationToken.None);
    }

    internal static async Task<List<AthleteClaim>> GetClaimsOfAthleteAsync(CollectionFixture fixture, string slug)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<AthleteClaim>()
            .AsNoTracking()
            .Where(c => dbContext.Set<Athlete>().Any(a => a.AthleteId == c.AthleteId && a.Slug == slug))
            .ToListAsync(CancellationToken.None);
    }

    internal static async Task<int> GetAthleteIdAsync(CollectionFixture fixture, string slug)
    {
        await using AsyncServiceScope scope = fixture.Factory!.Services.CreateAsyncScope();
        ResultsDbContext dbContext = scope.ServiceProvider.GetRequiredService<ResultsDbContext>();
        return await dbContext.Set<Athlete>()
            .Where(a => a.Slug == slug)
            .Select(a => a.AthleteId)
            .SingleAsync(CancellationToken.None);
    }
}
