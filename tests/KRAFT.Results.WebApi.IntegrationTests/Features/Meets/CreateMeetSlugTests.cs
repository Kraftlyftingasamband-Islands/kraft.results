using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

[Collection(nameof(MeetsCollection))]
public sealed class CreateMeetSlugTests(CollectionFixture fixture) : IAsyncDisposable
{
    private const string Path = "/meets";

    private readonly HttpClient _authorizedHttpClient = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _meetSlugs = [];

    [Fact]
    public async Task ReturnsSlugFromTitleAndYear_WhenSlugIsFree()
    {
        // Arrange
        string title = $"Slug {Guid.NewGuid():N}";

        // Act
        string slug = await CreateMeetAsync(title, new DateOnly(2025, 3, 1));

        // Assert
        slug.ShouldBe($"slug-{title[5..]}-2025");
    }

    [Fact]
    public async Task ReturnsFirstFreeSuffix_WhenSecondAndThirdMeetShareTitleAndYear()
    {
        // Arrange
        string title = $"Slug {Guid.NewGuid():N}";
        string baseSlug = await CreateMeetAsync(title, new DateOnly(2025, 3, 1));

        // Act
        string second = await CreateMeetAsync(title, new DateOnly(2025, 6, 1));
        string third = await CreateMeetAsync(title, new DateOnly(2025, 9, 1));

        // Assert
        second.ShouldBe($"{baseSlug}-2");
        third.ShouldBe($"{baseSlug}-3");
    }

    [Fact]
    public async Task OpensEachMeetBySlug_WhenMeetsShareTitleAndYear()
    {
        // Arrange
        string title = $"Slug {Guid.NewGuid():N}";
        string first = await CreateMeetAsync(title, new DateOnly(2025, 3, 1));
        string second = await CreateMeetAsync(title, new DateOnly(2025, 6, 1));

        // Act
        MeetDetails? firstDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{first}", CancellationToken.None);
        MeetDetails? secondDetails = await _authorizedHttpClient.GetFromJsonAsync<MeetDetails>($"{Path}/{second}", CancellationToken.None);

        // Assert
        firstDetails.ShouldNotBeNull();
        secondDetails.ShouldNotBeNull();
        firstDetails.StartDate.ShouldBe(new DateOnly(2025, 3, 1));
        secondDetails.StartDate.ShouldBe(new DateOnly(2025, 6, 1));
    }

    [Fact]
    public async Task ShortensBaseToFitColumn_WhenSuffixedSlugWouldExceedMaxLength()
    {
        // Arrange
        string guid = Guid.NewGuid().ToString("N");
        string title = guid + new string('a', 100 - " 2025".Length - guid.Length);
        string baseSlug = await CreateMeetAsync(title, new DateOnly(2025, 3, 1));

        // Act
        string second = await CreateMeetAsync(title, new DateOnly(2025, 6, 1));

        // Assert
        baseSlug.Length.ShouldBe(100);
        second.ShouldBe($"{baseSlug[..98]}-2");
    }

    [Fact]
    public async Task ReturnsConflict_WithSlugExistsCode_WhenAnotherMeetTakesSlugBeforeSave()
    {
        // Arrange
        string title = $"Slug {Guid.NewGuid():N}";
        await using WebApplicationFactory<Program> racingFactory = fixture.Factory!.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { });
                services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(new ConcurrentMeetInterceptor()));
            });
        });
        using HttpClient racingClient = racingFactory.CreateClient();
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle(title)
            .WithStartDate(new DateOnly(2025, 3, 1))
            .Build();
        _meetSlugs.Add($"slug-{title[5..]}-2025");

        // Act
        HttpResponseMessage response = await racingClient.PostAsJsonAsync(Path, command, CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);
        error.ShouldNotBeNull();
        error.Code.ShouldBe("Meets.SlugExists");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (string slug in _meetSlugs)
        {
            await _authorizedHttpClient.DeleteAsync($"{Path}/{slug}", CancellationToken.None);
        }

        _authorizedHttpClient.Dispose();
    }

    private async Task<string> CreateMeetAsync(string title, DateOnly startDate)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithTitle(title)
            .WithStartDate(startDate)
            .Build();

        HttpResponseMessage response = await _authorizedHttpClient.PostAsJsonAsync(Path, command, CancellationToken.None);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        string? location = response.Headers.Location?.ToString();
        location.ShouldNotBeNull();

        string slug = location.TrimStart('/');
        _meetSlugs.Add(slug);

        return slug;
    }

    // Plays a concurrent request that saves a meet with the same slug after this request chose it.
    private sealed class ConcurrentMeetInterceptor : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Meet? meet = eventData.Context!.ChangeTracker.Entries<Meet>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity)
                .FirstOrDefault();

            if (meet is not null)
            {
                await using SqlConnection connection = new(eventData.Context.Database.GetConnectionString());
                await connection.OpenAsync(cancellationToken);
                await using SqlCommand command = new(
                    """
                    INSERT INTO Meets (Title, Slug, StartDate, EndDate, CalcPlaces, PublishedResults, ResultModeId, IsRaw, MeetTypeId, IsInTeamCompetition, ShowWilks, ShowTeamPoints, ShowBodyWeight, ShowTeams, RecordsPossible, PublishedInCalendar)
                    VALUES (@title, @slug, '2025-01-01', '2025-01-01', 1, 1, 1, 0, 1, 0, 1, 0, 1, 0, 1, 1);
                    """,
                    connection);
                command.Parameters.AddWithValue("@title", meet.Title);
                command.Parameters.AddWithValue("@slug", meet.Slug);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
