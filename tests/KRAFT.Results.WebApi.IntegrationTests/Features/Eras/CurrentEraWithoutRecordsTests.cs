using System.Net.Http.Json;

using KRAFT.Results.Contracts.Eras;
using KRAFT.Results.Contracts.Records;

using Microsoft.AspNetCore.Mvc.Testing;

using Shouldly;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Eras;

public sealed class CurrentEraWithoutRecordsTests(SqlServerFixture sqlServer) : IAsyncLifetime
{
    private static readonly DateTimeOffset InSecondEra = new(2028, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private TwoEraDatabase _database = null!;
    private WebApplicationFactory<Program> _host = null!;
    private HttpClient _httpClient = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await TwoEraDatabase.CreateAsync(sqlServer);
        _host = _database.CreateHostAt(InSecondEra);
        _httpClient = _host.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _httpClient.Dispose();
        await _host.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Fact]
    public async Task Eras_ListTheCurrentEra_WhenItHasNoRecords()
    {
        // Act
        List<EraSummary>? eras = await _httpClient.GetFromJsonAsync<List<EraSummary>>("/eras", CancellationToken.None);

        // Assert
        EraSummary era = eras.ShouldNotBeNull().ShouldHaveSingleItem();
        era.Slug.ShouldBe(TwoEraDatabase.SecondEraSlug);
        era.IsCurrent.ShouldBeTrue();
        era.HasClassicRecords.ShouldBeFalse();
        era.HasEquippedRecords.ShouldBeFalse();
    }

    [Fact]
    public async Task Board_ListsTheWeightClassesWithoutRecords()
    {
        // Act
        List<RecordGroup>? groups = await _httpClient.GetFromJsonAsync<List<RecordGroup>>(
            "/records?gender=m&ageCategory=open",
            CancellationToken.None);

        // Assert
        List<RecordEntry> entries = groups.ShouldNotBeNull()[0].Records.ToList();
        entries.Select(e => e.WeightCategory).ShouldBe(["83", "105"]);
        entries.ShouldAllBe(e => e.Weight == 0m);
    }
}
