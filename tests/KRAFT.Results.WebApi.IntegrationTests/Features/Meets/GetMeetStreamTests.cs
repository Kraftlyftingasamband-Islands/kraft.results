using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;

using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;
using KRAFT.Results.WebApi.IntegrationTests.Builders;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Meets;

// The live meet stream. Saves made through one test host signal only the streams open on that host, so each test
// saves through the client its stream is open on.
[Collection(nameof(MeetsCollection))]
public sealed class GetMeetStreamTests(CollectionFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _admin = fixture.CreateAuthorizedHttpClient();
    private readonly List<string> _meetSlugs = [];
    private readonly List<string> _athleteSlugs = [];
    private readonly List<(int MeetId, int ParticipationId)> _participations = [];
    private readonly List<IAsyncDisposable> _disposables = [];
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(60));

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (IAsyncDisposable disposable in Enumerable.Reverse(_disposables))
        {
            await disposable.DisposeAsync();
        }

        foreach ((int meetId, int participationId) in _participations)
        {
            await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}", CancellationToken.None);
        }

        foreach (string slug in _meetSlugs)
        {
            await _admin.DeleteAsync($"/meets/{slug}", CancellationToken.None);
        }

        foreach (string slug in _athleteSlugs)
        {
            await _admin.DeleteAsync($"/athletes/{slug}", CancellationToken.None);
        }

        _admin.Dispose();
        _timeout.Dispose();
    }

    [Fact]
    public async Task ReturnsNotFound_ForUnknownMeet()
    {
        // Act
        HttpResponseMessage response = await _admin.GetAsync("/meets/no-such-meet-for-stream/stream", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task ReturnsNotFound_ForMeetThatIsNotOngoing(int startsInDays)
    {
        // Arrange
        string slug = await CreateMeetAsync(_admin, startsInDays);

        // Act
        HttpResponseMessage response = await _admin.GetAsync($"/meets/{slug}/stream", CancellationToken.None);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnswersEventStream_WithAConnectedEventCarryingOnlyTheSlug()
    {
        // Arrange
        string slug = await CreateMeetAsync(_admin);
        using HttpClient visitor = fixture.Factory!.CreateClient();

        // Act
        EventStream stream = await OpenAsync(visitor, slug);

        // Assert
        stream.ContentType.ShouldBe("text/event-stream");
        SseItem<string> first = (await stream.NextAsync()).ShouldNotBeNull();
        first.EventType.ShouldBe(MeetStreamEvent.Connected);
        first.Data.ShouldBe(slug);
    }

    [Fact]
    public async Task SendsChanged_WhenAnAttemptIsSaved()
    {
        // Arrange
        string slug = await CreateMeetAsync(_admin);
        (int meetId, int participationId) = await AddParticipantAsync(_admin, slug);
        EventStream stream = await OpenConnectedAsync(_admin, slug);

        // Act
        await RecordAttemptAsync(_admin, meetId, participationId);

        // Assert
        SseItem<string> next = (await stream.NextAsync()).ShouldNotBeNull();
        next.EventType.ShouldBe(MeetStreamEvent.Changed);
        next.Data.ShouldBe(slug);
    }

    [Fact]
    public async Task SendsChanged_WhenAnAttemptIsDeleted()
    {
        // Arrange
        string slug = await CreateMeetAsync(_admin);
        (int meetId, int participationId) = await AddParticipantAsync(_admin, slug);
        await RecordAttemptAsync(_admin, meetId, participationId);
        EventStream stream = await OpenConnectedAsync(_admin, slug);

        // Act
        HttpResponseMessage response = await _admin.DeleteAsync($"/meets/{meetId}/participants/{participationId}/attempts/1/1", CancellationToken.None);
        response.EnsureSuccessStatusCode();

        // Assert
        (await stream.NextAsync()).ShouldNotBeNull().EventType.ShouldBe(MeetStreamEvent.Changed);
    }

    [Fact]
    public async Task SendsChanged_WhenAParticipantIsAdded()
    {
        // Arrange
        string slug = await CreateMeetAsync(_admin);
        EventStream stream = await OpenConnectedAsync(_admin, slug);

        // Act
        await AddParticipantAsync(_admin, slug);

        // Assert
        (await stream.NextAsync()).ShouldNotBeNull().EventType.ShouldBe(MeetStreamEvent.Changed);
    }

    [Fact]
    public async Task SendsChanged_WhenTheMeetIsEdited()
    {
        // Arrange
        string slug = await CreateMeetAsync(_admin);
        EventStream stream = await OpenConnectedAsync(_admin, slug);
        UpdateMeetCommand command = new UpdateMeetCommandBuilder()
            .WithTitle($"Live edit {Guid.NewGuid():N}")
            .WithStartDate(DateOnly.FromDateTime(DateTime.UtcNow))
            .Build();

        // Act
        HttpResponseMessage response = await _admin.PutAsJsonAsync($"/meets/{slug}", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        // Assert
        (await stream.NextAsync()).ShouldNotBeNull().EventType.ShouldBe(MeetStreamEvent.Changed);
    }

    [Fact]
    public async Task SignalsOnlyTheMeetOfTheSavedAttempt()
    {
        // Arrange
        WebApplicationFactory<Program> factory = CreateAuthorizedFactory();
        using HttpClient client = factory.CreateClient();
        string slug = await CreateMeetAsync(client);
        (int meetId, int participationId) = await AddParticipantAsync(client, slug);
        MeetChangeSignal signal = factory.Services.GetRequiredService<MeetChangeSignal>();
        using MeetChangeSubscription savedMeet = signal.Subscribe(meetId);
        using MeetChangeSubscription otherMeet = signal.Subscribe(int.MaxValue);

        // Act
        await RecordAttemptAsync(client, meetId, participationId);

        // Assert
        savedMeet.Reader.TryRead(out bool _).ShouldBeTrue();
        otherMeet.Reader.TryRead(out bool _).ShouldBeFalse();
    }

    [Fact]
    public async Task SendsHeartbeat_WhenNothingChangedForFiveMinutes()
    {
        // Arrange
        ManualTimeProvider clock = new();
        using HttpClient client = CreateAuthorizedFactory(clock).CreateClient();
        string slug = await CreateMeetAsync(client);
        EventStream stream = await OpenConnectedAsync(client, slug);
        await WaitForHeartbeatTimerAsync(clock);

        // Act
        clock.Advance(GetMeetStreamHandler.HeartbeatInterval);

        // Assert
        SseItem<string> next = (await stream.NextAsync()).ShouldNotBeNull();
        next.EventType.ShouldBe(MeetStreamEvent.Heartbeat);
        next.Data.ShouldBe(slug);
    }

    [Fact]
    public async Task Ends_AfterTheMeetsLastDay()
    {
        // Arrange
        ManualTimeProvider clock = new();
        using HttpClient client = CreateAuthorizedFactory(clock).CreateClient();
        string slug = await CreateMeetAsync(client);
        EventStream stream = await OpenConnectedAsync(client, slug);
        await WaitForHeartbeatTimerAsync(clock);

        // Act
        clock.Advance(TimeSpan.FromDays(2));

        // Assert
        (await stream.NextAsync()).ShouldNotBeNull().EventType.ShouldBe(MeetStreamEvent.Heartbeat);
        (await stream.NextAsync()).ShouldBeNull();
    }

    private static async Task WaitForHeartbeatTimerAsync(ManualTimeProvider clock)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));

        while (clock.ActiveTimerCount == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private static async Task RecordAttemptAsync(HttpClient client, int meetId, int participationId)
    {
        RecordAttemptCommand command = new RecordAttemptCommandBuilder().WithWeight(100.0m).WithGood(true).Build();
        HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/meets/{meetId}/participants/{participationId}/attempts/1/1",
            command,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private WebApplicationFactory<Program> CreateAuthorizedFactory(ManualTimeProvider? clock = null)
    {
        WebApplicationFactory<Program> factory = fixture.Factory!.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { });

                if (clock is not null)
                {
                    services.AddSingleton<TimeProvider>(clock);
                }
            }));
        _disposables.Add(factory);
        return factory;
    }

    private async Task<string> CreateMeetAsync(HttpClient client, int startsInDays = 0)
    {
        CreateMeetCommand command = new CreateMeetCommandBuilder()
            .WithStartDate(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(startsInDays))
            .Build();
        HttpResponseMessage response = await client.PostAsJsonAsync("/meets", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        string slug = response.Headers.Location!.ToString().TrimStart('/');
        _meetSlugs.Add(slug);
        return slug;
    }

    private async Task<(int MeetId, int ParticipationId)> AddParticipantAsync(HttpClient client, string meetSlug)
    {
        string firstName = $"Live{UniqueShortCode.Next()}";
        const string lastName = "Stream";
        CreateAthleteCommand athlete = new CreateAthleteCommandBuilder()
            .WithFirstName(firstName)
            .WithLastName(lastName)
            .WithDateOfBirth(new DateOnly(1990, 1, 1))
            .Build();
        HttpResponseMessage athleteResponse = await client.PostAsJsonAsync("/athletes", athlete, CancellationToken.None);
        athleteResponse.EnsureSuccessStatusCode();
        string athleteSlug = Slug.Create($"{firstName} {lastName}");
        _athleteSlugs.Add(athleteSlug);

        MeetDetails meet = (await client.GetFromJsonAsync<MeetDetails>($"/meets/{meetSlug}", CancellationToken.None))!;
        AddParticipantCommand command = new AddParticipantCommandBuilder()
            .WithAthleteSlug(athleteSlug)
            .WithBodyWeight(80.5m)
            .Build();
        HttpResponseMessage response = await client.PostAsJsonAsync($"/meets/{meet.MeetId}/participants", command, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        int participationId = (await response.Content.ReadFromJsonAsync<AddParticipantResponse>(CancellationToken.None))!.ParticipationId;

        _participations.Add((meet.MeetId, participationId));
        return (meet.MeetId, participationId);
    }

    private async Task<EventStream> OpenConnectedAsync(HttpClient client, string slug)
    {
        EventStream stream = await OpenAsync(client, slug);
        (await stream.NextAsync()).ShouldNotBeNull().EventType.ShouldBe(MeetStreamEvent.Connected);
        return stream;
    }

    private async Task<EventStream> OpenAsync(HttpClient client, string slug)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"/meets/{slug}/stream");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _timeout.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        Stream body = await response.Content.ReadAsStreamAsync(_timeout.Token);
        IAsyncEnumerator<SseItem<string>> events = SseParser.Create(body).EnumerateAsync(_timeout.Token).GetAsyncEnumerator(_timeout.Token);

        EventStream stream = new(response, events);
        _disposables.Add(stream);
        return stream;
    }

    private sealed class EventStream(HttpResponseMessage response, IAsyncEnumerator<SseItem<string>> events) : IAsyncDisposable
    {
        public string? ContentType => response.Content.Headers.ContentType?.MediaType;

        // Null when the server ended the stream.
        public async Task<SseItem<string>?> NextAsync() =>
            await events.MoveNextAsync() ? events.Current : null;

        public async ValueTask DisposeAsync()
        {
            await events.DisposeAsync();
            response.Dispose();
        }
    }
}
