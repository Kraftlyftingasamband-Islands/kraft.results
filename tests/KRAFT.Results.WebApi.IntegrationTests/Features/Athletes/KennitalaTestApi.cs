using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;

using KRAFT.Results.Contracts.Athletes;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Athletes;

internal static class KennitalaTestApi
{
    // Kennitala is unique in the database, and many tests share a date of birth, so only 1000 numbers exist per date.
    private static readonly ConcurrentDictionary<string, byte> Issued = new();

    // A date of birth per test keeps kennitölur unique across tests that share a database.
    internal static DateOnly RandomDateOfBirth() =>
        new DateOnly(1950, 1, 1).AddDays(RandomNumberGenerator.GetInt32(0, 55 * 365));

    // DDMMYY, three digits that carry no rule here, and the century digit.
    internal static string KennitalaFor(DateOnly dateOfBirth)
    {
        char century = dateOfBirth.Year switch
        {
            < 1900 => '8',
            < 2000 => '9',
            _ => '0',
        };

        string date = $"{dateOfBirth.Day:D2}{dateOfBirth.Month:D2}{dateOfBirth.Year % 100:D2}";
        int start = RandomNumberGenerator.GetInt32(0, 1000);

        for (int offset = 0; offset < 1000; offset++)
        {
            string middle = ((start + offset) % 1000).ToString("D3", CultureInfo.InvariantCulture);
            string kennitala = $"{date}{middle}{century}";

            if (Issued.TryAdd(kennitala, 0))
            {
                return kennitala;
            }
        }

        throw new InvalidOperationException($"Every test kennitala for {dateOfBirth} is already issued.");
    }

    internal static string Formatted(string digits) => $"{digits[..6]}-{digits[6..]}";

    internal static Task<HttpResponseMessage> GetAsync(HttpClient client, string slug) =>
        client.GetAsync($"/athletes/{slug}/kennitala", CancellationToken.None);

    internal static async Task<string?> ReadAsync(HttpClient client, string slug)
    {
        HttpResponseMessage response = await GetAsync(client, slug);
        response.EnsureSuccessStatusCode();
        AthleteKennitala? body = await response.Content.ReadFromJsonAsync<AthleteKennitala>(CancellationToken.None);
        return body!.Kennitala;
    }

    internal static Task<HttpResponseMessage> PutAsync(HttpClient client, string slug, string? kennitala) =>
        client.PutAsJsonAsync($"/athletes/{slug}/kennitala", new SetAthleteKennitalaCommand(kennitala), CancellationToken.None);

    internal static async Task SaveAsync(HttpClient client, string slug, string? kennitala)
    {
        HttpResponseMessage response = await PutAsync(client, slug, kennitala);
        response.EnsureSuccessStatusCode();
    }
}
