using System.Net.Http.Json;

using KRAFT.Results.Contracts.Records;

namespace KRAFT.Results.WebApi.IntegrationTests.Builders;

internal static class StandardSeeding
{
    // A null weight removes the standard. Records follow once the record computation channel has drained.
    internal static async Task SaveStandardAsync(
        this HttpClient adminClient,
        string gender,
        string ageCategory,
        string equipmentType,
        string weightClass,
        string lift,
        decimal? weight,
        string? era = null)
    {
        HttpResponseMessage response = await adminClient.PutAsJsonAsync(
            "/records/standards",
            new SaveRecordStandardsCommand(gender, ageCategory, equipmentType, era, [new RecordStandardEntry(weightClass, lift, weight)]),
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }
}
