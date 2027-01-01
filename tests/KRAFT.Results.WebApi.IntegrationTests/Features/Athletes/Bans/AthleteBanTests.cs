using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Tests.Shared;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Claims;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes.Bans;

[Collection(nameof(AthleteBanTestsCollection))]
public sealed class AthleteBanTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const string NotFoundCode = "Bans.NotFound";

    private static readonly DateOnly From = new(2025, 3, 1);
    private static readonly DateOnly To = new(2025, 8, 31);

    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _athleteSlugs = [];
    private string _slug = string.Empty;

    public enum Route
    {
        Get,
        Post,
        Put,
        Delete,
    }

    public enum Caller
    {
        Anonymous,
        UserWithoutRole,
        MeetOperator,
        ClubAdmin,
    }

    public static TheoryData<Route, Caller> Refusals() =>
        new MatrixTheoryData<Route, Caller>(Enum.GetValues<Route>(), Enum.GetValues<Caller>());

    public async ValueTask InitializeAsync() => _slug = await CreateAthleteAsync();

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _athleteSlugs)
        {
            await _admin.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _admin.Dispose();
    }

    [Fact]
    public async Task Get_ReturnsBansNewestFirst_WithDatesWithoutTime()
    {
        // Arrange
        int older = await _admin.AddBanAsync(_slug, new DateOnly(2020, 1, 1), new DateOnly(2020, 2, 1));
        int shorter = await _admin.AddBanAsync(_slug, new DateOnly(2022, 1, 1), new DateOnly(2022, 2, 1));
        int longer = await _admin.AddBanAsync(_slug, new DateOnly(2022, 1, 1), new DateOnly(2022, 3, 1));

        // Act
        HttpResponseMessage response = await _admin.GetAsync(BansPath(_slug), CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string json = await response.Content.ReadAsStringAsync(CancellationToken.None);
        using JsonDocument document = JsonDocument.Parse(json);
        document.RootElement.EnumerateArray()
            .Select(b => (b.GetProperty("banId").GetInt32(), b.GetProperty("from").GetString(), b.GetProperty("to").GetString()))
            .ShouldBe([
                (longer, "2022-01-01", "2022-03-01"),
                (shorter, "2022-01-01", "2022-02-01"),
                (older, "2020-01-01", "2020-02-01"),
            ]);
    }

    [Fact]
    public async Task Get_ListsStoredBansByDate_WithTheHighestIdFirstAmongEqualPeriods()
    {
        // Arrange
        await InsertBanAsync(_slug, new DateTime(2022, 1, 1, 13, 0, 0, DateTimeKind.Unspecified), new DateTime(2022, 2, 1, 13, 0, 0, DateTimeKind.Unspecified));
        await InsertBanAsync(_slug, new DateTime(2022, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2022, 2, 1, 0, 0, 0, DateTimeKind.Unspecified));

        // Act
        List<AthleteBan> bans = await GetBansAsync(_slug);

        // Assert
        (DateOnly, DateOnly) period = (new DateOnly(2022, 1, 1), new DateOnly(2022, 2, 1));
        bans.Select(b => (b.From, b.To)).ShouldBe([period, period]);
        bans[0].BanId.ShouldBeGreaterThan(bans[1].BanId);
    }

    [Fact]
    public async Task Post_ReturnsCreated_WithTheNewId()
    {
        // Act
        HttpResponseMessage response = await PostAsync(_admin, _slug, From, To);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        string json = await response.Content.ReadAsStringAsync(CancellationToken.None);
        using JsonDocument document = JsonDocument.Parse(json);
        int banId = document.RootElement.GetProperty("banId").GetInt32();
        response.Headers.Location!.ToString().ShouldBe($"/athletes/{_slug}/bans/{banId}");
        (await GetBansAsync(_slug)).ShouldBe([new AthleteBan(banId, From, To)]);
    }

    [Fact]
    public async Task Put_ReturnsNoContent_AndStoresThePeriod()
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);

        // Act
        HttpResponseMessage response = await PutAsync(_admin, _slug, banId, new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetBansAsync(_slug)).ShouldBe([new AthleteBan(banId, new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1))]);
    }

    [Fact]
    public async Task Delete_ReturnsNoContent_AndRemovesTheBan()
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);

        // Act
        HttpResponseMessage response = await DeleteAsync(_admin, _slug, banId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetBansAsync(_slug)).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task RefusesCallerWhoIsNotAGlobalAdmin(Route route, Caller caller)
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);
        using HttpClient client = await CreateClientAsync(caller);

        // Act
        HttpResponseMessage response = await SendAsync(client, route, _slug, banId);

        // Assert
        response.StatusCode.ShouldBe(caller == Caller.Anonymous ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden);
        (await GetBansAsync(_slug)).ShouldBe([new AthleteBan(banId, From, To)]);
    }

    [Theory]
    [InlineData(Route.Post)]
    [InlineData(Route.Put)]
    [InlineData(Route.Delete)]
    public async Task ReturnsUnauthorized_WhenCallerHasNoNameClaim(Route route)
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);
        using HttpClient client = fixture.CreateNoNameClaimHttpClient();

        // Act
        HttpResponseMessage response = await SendAsync(client, route, _slug, banId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await GetBansAsync(_slug)).ShouldBe([new AthleteBan(banId, From, To)]);
    }

    [Theory]
    [InlineData(Route.Get)]
    [InlineData(Route.Post)]
    [InlineData(Route.Put)]
    [InlineData(Route.Delete)]
    public async Task ReturnsNotFound_WhenAthleteIsUnknown(Route route)
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);

        // Act
        HttpResponseMessage response = await SendAsync(_admin, route, "no-such-athlete", banId);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetBansAsync(_slug)).ShouldBe([new AthleteBan(banId, From, To)]);
    }

    [Theory]
    [InlineData(Route.Put)]
    [InlineData(Route.Delete)]
    public async Task ReturnsNotFound_WhenBanIsUnknown(Route route)
    {
        // Act
        HttpResponseMessage response = await SendAsync(_admin, route, _slug, int.MaxValue);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.NotFound, NotFoundCode);
    }

    [Theory]
    [InlineData(Route.Put)]
    [InlineData(Route.Delete)]
    public async Task ReturnsNotFound_WhenBanBelongsToAnotherAthlete(Route route)
    {
        // Arrange
        string other = await CreateAthleteAsync();
        int banId = await _admin.AddBanAsync(other, From, To);

        // Act
        HttpResponseMessage response = await SendAsync(_admin, route, _slug, banId);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.NotFound, NotFoundCode);
        (await GetBansAsync(other)).ShouldBe([new AthleteBan(banId, From, To)]);
    }

    [Theory]
    [InlineData("2025-03-02", "2025-03-01", ErrorCodes.BansFromDateAfterToDate)]
    [InlineData("2200-01-01", "1800-01-01", ErrorCodes.BansFromDateAfterToDate)]
    [InlineData("1899-12-31", "2025-01-01", ErrorCodes.BansDateOutOfRange)]
    [InlineData("2025-01-01", "2101-01-01", ErrorCodes.BansDateOutOfRange)]
    public async Task PostAndPut_RefuseAnInvalidPeriod(string from, string to, string code)
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);
        DateOnly fromDate = DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture);
        DateOnly toDate = DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        HttpResponseMessage post = await PostAsync(_admin, _slug, fromDate, toDate);
        HttpResponseMessage put = await PutAsync(_admin, _slug, banId, fromDate, toDate);

        // Assert
        await ShouldBeErrorAsync(post, HttpStatusCode.BadRequest, code);
        await ShouldBeErrorAsync(put, HttpStatusCode.BadRequest, code);
        (await GetBansAsync(_slug)).ShouldBe([new AthleteBan(banId, From, To)]);
    }

    [Theory]
    [InlineData("{}", ErrorCodes.BansDateOutOfRange)]
    [InlineData("""{"from":"2025-01-01"}""", ErrorCodes.BansFromDateAfterToDate)]
    [InlineData("""{"to":"2025-01-01"}""", ErrorCodes.BansDateOutOfRange)]
    public async Task Post_RefusesAMissingDate(string body, string code)
    {
        // Act
        using StringContent content = new(body, Encoding.UTF8, "application/json");
        HttpResponseMessage response = await _admin.PostAsync(BansPath(_slug), content, CancellationToken.None);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.BadRequest, code);
        (await GetBansAsync(_slug)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("1900-01-01", "1900-01-01")]
    [InlineData("2100-12-31", "2100-12-31")]
    public async Task Post_AcceptsTheSameDayAtTheEndsOfTheAllowedRange(string from, string to)
    {
        // Arrange
        DateOnly fromDate = DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture);
        DateOnly toDate = DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        HttpResponseMessage response = await PostAsync(_admin, _slug, fromDate, toDate);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Post_ReturnsConflict_WhenThePeriodIsAlreadyBanned()
    {
        // Arrange
        await InsertBanAsync(_slug, From.ToDateTime(new TimeOnly(12, 0)), To.ToDateTime(new TimeOnly(12, 0)));

        // Act
        HttpResponseMessage response = await PostAsync(_admin, _slug, From, To);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, ErrorCodes.BansDuplicate);
        (await GetBansAsync(_slug)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Put_ReturnsConflict_WhenAnotherBanHasThePeriod()
    {
        // Arrange
        await _admin.AddBanAsync(_slug, From, To);
        int banId = await _admin.AddBanAsync(_slug, From, To.AddDays(1));

        // Act
        HttpResponseMessage response = await PutAsync(_admin, _slug, banId, From, To);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.Conflict, ErrorCodes.BansDuplicate);
    }

    [Fact]
    public async Task Put_ReturnsNoContent_WhenThePeriodIsUnchanged()
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);

        // Act
        HttpResponseMessage response = await PutAsync(_admin, _slug, banId, From, To);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Post_SavesOverlappingAndFuturePeriods()
    {
        // Arrange
        await _admin.AddBanAsync(_slug, From, To);
        DateOnly future = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(5);

        // Act
        HttpResponseMessage overlapping = await PostAsync(_admin, _slug, From.AddDays(1), To.AddDays(1));
        HttpResponseMessage later = await PostAsync(_admin, _slug, future, future.AddYears(1));

        // Assert
        overlapping.StatusCode.ShouldBe(HttpStatusCode.Created);
        later.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await GetBansAsync(_slug)).Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(Route.Post)]
    [InlineData(Route.Put)]
    [InlineData(Route.Delete)]
    public async Task Change_MarksTheAthleteModified_AndLogsWhoMadeIt(Route route)
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);
        await fixture.ExecuteSqlAsync($"UPDATE Athletes SET ModifiedOn = '2000-01-01', ModifiedBy = 'nobody' WHERE Slug = {_slug}");
        using BanLogProvider log = new();
        await using WebApplicationFactory<Program> factory = fixture.CreateAuthorizedFactoryWithRecordComputation()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(log)));
        using HttpClient client = factory.CreateClient();
        DateTime before = DateTime.UtcNow.AddSeconds(-1);

        // Act
        HttpResponseMessage response = await SendAsync(client, route, _slug, banId);

        // Assert
        response.IsSuccessStatusCode.ShouldBeTrue();
        int athleteId = (await fixture.SqlQueryAsync<int>($"SELECT AthleteId AS Value FROM Athletes WHERE Slug = {_slug}")).Single();
        DateTime modifiedOn = (await fixture.SqlQueryAsync<DateTime>($"SELECT ModifiedOn AS Value FROM Athletes WHERE Slug = {_slug}")).Single();
        string modifiedBy = (await fixture.SqlQueryAsync<string>($"SELECT ModifiedBy AS Value FROM Athletes WHERE Slug = {_slug}")).Single();
        modifiedOn.ShouldBeGreaterThan(before);
        modifiedBy.ShouldBe(TestSeedConstants.User.Username);

        int changedBanId = route == Route.Post
            ? (await GetBansAsync(_slug)).Max(b => b.BanId)
            : banId;
        IReadOnlyDictionary<string, object?> entry = log.Entries.ShouldHaveSingleItem();
        entry["AthleteId"].ShouldBe(athleteId);
        entry["BanId"].ShouldBe(changedBanId);
        entry["Username"].ShouldBe(TestSeedConstants.User.Username);
    }

    [Theory]
    [InlineData(Route.Put, 0)]
    [InlineData(Route.Put, 1)]
    [InlineData(Route.Delete, 0)]
    public async Task ReturnsNotFound_WhenAnotherRequestRemovedTheBanMeanwhile(Route route, int daysMoved)
    {
        // Arrange
        int banId = await _admin.AddBanAsync(_slug, From, To);
        RemoveBanBeforeSave interceptor = new(() => fixture.ExecuteSqlAsync($"DELETE FROM Bans WHERE BanId = {banId}"));
        await using WebApplicationFactory<Program> factory = fixture.CreateAuthorizedFactoryWithRecordComputation()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(interceptor))));
        using HttpClient client = factory.CreateClient();

        // Act
        HttpResponseMessage response = route == Route.Put
            ? await PutAsync(client, _slug, banId, From, To.AddDays(daysMoved))
            : await DeleteAsync(client, _slug, banId);

        // Assert
        await ShouldBeErrorAsync(response, HttpStatusCode.NotFound, NotFoundCode);
    }

    [Fact]
    public async Task DeletingAnAthleteWithoutParticipations_DeletesTheBans()
    {
        // Arrange
        await _admin.AddBanAsync(_slug, From, To);
        int athleteId = (await fixture.SqlQueryAsync<int>($"SELECT AthleteId AS Value FROM Athletes WHERE Slug = {_slug}")).Single();

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/athletes/{_slug}", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await fixture.SqlQueryAsync<int>($"SELECT COUNT(*) AS Value FROM Bans WHERE AthleteId = {athleteId}")).Single().ShouldBe(0);
    }

    private static string BansPath(string slug) => $"/athletes/{slug}/bans";

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string slug, DateOnly from, DateOnly to) =>
        client.PostAsJsonAsync(BansPath(slug), new AddBanCommand(from, to), CancellationToken.None);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string slug, int banId, DateOnly from, DateOnly to) =>
        client.PutAsJsonAsync($"{BansPath(slug)}/{banId}", new CorrectBanCommand(from, to), CancellationToken.None);

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string slug, int banId) =>
        client.DeleteAsync($"{BansPath(slug)}/{banId}", CancellationToken.None);

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, Route route, string slug, int banId) =>
        route switch
        {
            Route.Get => client.GetAsync(BansPath(slug), CancellationToken.None),
            Route.Post => PostAsync(client, slug, new DateOnly(2024, 1, 1), new DateOnly(2024, 2, 1)),
            Route.Put => PutAsync(client, slug, banId, new DateOnly(2024, 1, 1), new DateOnly(2024, 2, 1)),
            _ => DeleteAsync(client, slug, banId),
        };

    private static async Task ShouldBeErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull().Code.ShouldBe(code);
    }

    private async Task<List<AthleteBan>> GetBansAsync(string slug) =>
        (await _admin.GetFromJsonAsync<List<AthleteBan>>(BansPath(slug), CancellationToken.None))!;

    private async Task<string> CreateAthleteAsync()
    {
        string slug = await AthleteClaimTestApi.CreateAthleteAsync(
            _admin, firstName: $"Ban{UniqueShortCode.Next()}", lastName: "Route");
        _athleteSlugs.Add(slug);
        return slug;
    }

    private Task InsertBanAsync(string slug, DateTime from, DateTime to) =>
        fixture.ExecuteSqlAsync(
            $"INSERT INTO Bans (AthleteId, FromDate, ToDate) SELECT AthleteId, {from}, {to} FROM Athletes WHERE Slug = {slug}");

    private async Task<HttpClient> CreateClientAsync(Caller caller)
    {
        switch (caller)
        {
            case Caller.Anonymous:
                return fixture.Factory!.CreateClient();
            case Caller.UserWithoutRole:
                return fixture.CreateNonAdminAuthorizedHttpClient();
            case Caller.MeetOperator:
                HttpClient client = fixture.Factory!.CreateClient();
                HttpResponseMessage login = await client.PostAsJsonAsync(
                    "/users/login",
                    new LoginCommand(TestSeedConstants.MeetOperatorUser.Username, TestSeedConstants.MeetOperatorUser.Password),
                    CancellationToken.None);
                login.EnsureSuccessStatusCode();
                AuthenticatedResponse? token = await login.Content.ReadFromJsonAsync<AuthenticatedResponse>(CancellationToken.None);
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
                return client;
            default:
                ClaimTestUser user = await AthleteClaimTestApi.CreateSignedInUserAsync(fixture, _admin);
                await ClubAdminTestApi.AppointAsync(_admin, user.UserId, await ClubAdminTestApi.CreateClubAsync(_admin));
                return user.Client;
        }
    }

    private sealed class RemoveBanBeforeSave(Func<Task> remove) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await remove();
            return result;
        }
    }

    // Keeps the values of each Information entry the ban handlers log.
    private sealed class BanLogProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<IReadOnlyDictionary<string, object?>> _entries = new();

        public IReadOnlyCollection<IReadOnlyDictionary<string, object?>> Entries => _entries;

        public ILogger CreateLogger(string categoryName) =>
            categoryName.Contains(".Features.Athletes.Bans.", StringComparison.Ordinal)
                ? new Logger(_entries)
                : NullLogger.Instance;

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<IReadOnlyDictionary<string, object?>> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Information && state is IEnumerable<KeyValuePair<string, object?>> values)
                {
                    entries.Enqueue(values.ToDictionary(v => v.Key, v => v.Value));
                }
            }
        }
    }
}
