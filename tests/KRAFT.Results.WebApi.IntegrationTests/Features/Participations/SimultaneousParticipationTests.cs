using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Collections;
using KRAFT.Results.WebApi.IntegrationTests.Features.Clubs.ClubAdmins;
using KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Participations;

// The request under test finds no participation, and another request stores one of the same lifter just before its insert.
[Collection(nameof(SimultaneousParticipationTestsCollection))]
public sealed class SimultaneousParticipationTests(CollectionFixture fixture) : IAsyncLifetime
{
    private const decimal OtherBodyWeight = 50.25m;
    private const decimal UnregisteredBodyWeight = 80.5m;

    private readonly HttpClient _otherClient = fixture.CreateAuthorizedHttpClient();
    private readonly ParticipationInsertInterceptor _interceptor = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private string _meet = string.Empty;
    private string _lifter = string.Empty;
    private int _meetId;

    public async ValueTask InitializeAsync()
    {
        _factory = fixture.CreateAuthorizedFactoryWithRecordComputation().WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<ResultsDbContext>(options => options.AddInterceptors(_interceptor))));
        _client = _factory.CreateClient();

        int clubId = await ClubAdminTestApi.CreateClubAsync(_otherClient);
        _meet = await NominationTestApi.CreateMeetAsync(_otherClient);
        _meetId = await NominationTestApi.MeetIdAsync(_otherClient, _meet);
        _lifter = await NominationTestApi.CreateLifterAsync(_otherClient, clubId);
    }

    public async ValueTask DisposeAsync()
    {
        _otherClient.Dispose();
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task AddsAnUnregisteredLifterOnce_WhenTwoRequestsArriveTogether()
    {
        // Act
        HttpResponseMessage[] responses = await Task.WhenAll(
            AddAsync(_client, UnregisteredBodyWeight),
            AddAsync(_otherClient, UnregisteredBodyWeight));

        // Assert
        responses.Select(r => r.StatusCode).Order().ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        await ShouldBeAlreadyRegisteredAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict));
        (await StoredBodyWeightsAsync()).ShouldBe([UnregisteredBodyWeight]);
    }

    [Fact]
    public async Task KeepsOnlyTheOtherParticipation_WhenAddingAnUnregisteredLifterLoses()
    {
        // Arrange
        _interceptor.BeforeNextInsert(StoreOtherParticipationAsync);

        // Act
        HttpResponseMessage response = await AddAsync(_client, UnregisteredBodyWeight);

        // Assert
        await ShouldBeAlreadyRegisteredAsync(response);
        (await StoredBodyWeightsAsync()).ShouldBe([OtherBodyWeight]);
    }

    [Fact]
    public async Task SavesNothingAndLeavesTheRegistrationUnattached_WhenAddingARegisteredLifterLoses()
    {
        // Arrange
        (int nominationId, decimal limit) = await NominationTestApi.RegisterInClassAsync(_otherClient, _meet, _lifter);
        _interceptor.BeforeNextInsert(StoreOtherParticipationAsync);

        // Act
        HttpResponseMessage response = await AddAsync(_client, limit - 1m);

        // Assert
        await ShouldBeAlreadyRegisteredAsync(response);
        (await StoredBodyWeightsAsync()).ShouldBe([OtherBodyWeight]);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).ParticipationId.ShouldBeNull();
    }

    [Fact]
    public async Task SavesNothingAndLeavesTheRegistrationUnattached_WhenWeighInLoses()
    {
        // Arrange
        (int nominationId, decimal limit) = await NominationTestApi.RegisterInClassAsync(_otherClient, _meet, _lifter);
        _interceptor.BeforeNextInsert(StoreOtherParticipationAsync);

        // Act
        HttpResponseMessage response = await WeighInAsync(limit - 1m);

        // Assert
        await ShouldBeAlreadyRegisteredAsync(response);
        (await StoredBodyWeightsAsync()).ShouldBe([OtherBodyWeight]);
        (await CountRequestedWeightsAsync()).ShouldBe(0);
        (await NominationTestApi.GetNominationAsync(fixture, nominationId)).ParticipationId.ShouldBeNull();
    }

    [Fact]
    public async Task AnswersServerError_WhenAddingAnUnregisteredLifterBreaksAnotherUniqueConstraint()
    {
        // Arrange
        _interceptor.BeforeNextInsert(BreakAnotherUniqueConstraint);

        // Act
        HttpResponseMessage response = await AddAsync(_client, UnregisteredBodyWeight);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task AnswersServerError_WhenWeighInBreaksAnotherUniqueConstraint()
    {
        // Arrange
        (_, decimal limit) = await NominationTestApi.RegisterInClassAsync(_otherClient, _meet, _lifter);
        _interceptor.BeforeNextInsert(BreakAnotherUniqueConstraint);

        // Act
        HttpResponseMessage response = await WeighInAsync(limit - 1m);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "SQL is a compile-time constant")]
    private static Task BreakAnotherUniqueConstraint(DbCommand command)
    {
        command.CommandText = "DECLARE @Other TABLE (Id int UNIQUE); INSERT INTO @Other VALUES (1), (1);";
        return Task.CompletedTask;
    }

    private static async Task ShouldBeAlreadyRegisteredAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None))!.Code.ShouldBe("Meets.AthleteAlreadyRegistered");
    }

    private Task StoreOtherParticipationAsync(DbCommand command) =>
        fixture.ExecuteSqlAsync(
            $"""
            INSERT INTO Participations (AthleteId, MeetId, Weight, WeightCategoryId, AgeCategoryId, Place, Disqualified, Squat, Benchpress, Deadlift, Total, Wilks, IPFPoints, LotNo)
            SELECT AthleteId, {_meetId}, {OtherBodyWeight}, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 1 FROM Athletes WHERE Slug = {_lifter};
            """);

    private Task<HttpResponseMessage> AddAsync(HttpClient client, decimal bodyWeight) =>
        client.PostAsJsonAsync($"/meets/{_meetId}/participants", new AddParticipantCommand(_lifter, bodyWeight, "open"), CancellationToken.None);

    private Task<HttpResponseMessage> WeighInAsync(decimal bodyWeight) =>
        _client.PutAsJsonAsync(
            $"/meets/{_meet}/preparation/weigh-in/{_lifter}",
            new WeighInCommand(bodyWeight, [new(Discipline.Squat, 100m)], Confirmed: true),
            CancellationToken.None);

    private Task<List<decimal>> StoredBodyWeightsAsync() =>
        fixture.SqlQueryAsync<decimal>($"SELECT Weight AS Value FROM Participations WHERE MeetId = {_meetId}");

    private async Task<int> CountRequestedWeightsAsync() =>
        (await fixture.SqlQueryAsync<int>($"SELECT COUNT(*) AS Value FROM RequestedWeights r JOIN Participations p ON p.ParticipationId = r.ParticipationId WHERE p.MeetId = {_meetId}")).Single();
}
