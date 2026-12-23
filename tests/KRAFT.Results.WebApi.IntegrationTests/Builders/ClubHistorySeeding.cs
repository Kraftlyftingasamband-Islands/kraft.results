using System.Net;
using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

namespace KRAFT.Results.WebApi.IntegrationTests.Builders;

// A result takes the club its athlete's history gives on the meet date, so a test that wants a result in a club
// records that club in the history through the API before adding the lifter.
internal static class ClubHistorySeeding
{
    // Only the meet's date is read with SQL: no endpoint looks a meet up by its id. The history is written through the API.
    internal static async Task GiveClubAtMeetAsync(CollectionFixture fixture, HttpClient httpClient, string athleteSlug, int? clubId, int meetId)
    {
        if (clubId is not int club)
        {
            return;
        }

        DateTime startDate = (await fixture.SqlQueryAsync<DateTime>($"SELECT StartDate AS Value FROM Meets WHERE MeetId = {meetId}")).Single();
        await GiveClubOnAsync(httpClient, athleteSlug, club, DateOnly.FromDateTime(startDate));
    }

    internal static async Task GiveClubOnAsync(HttpClient httpClient, string athleteSlug, int clubId, DateOnly day)
    {
        List<AthleteClubHistoryEntryDetails> entries = await GetEntriesAsync(httpClient, athleteSlug);

        AthleteClubHistoryEntryDetails? current = entries
            .Where(e => e.StartDate <= day)
            .MaxBy(e => e.StartDate);

        if (current?.ClubId == clubId)
        {
            return;
        }

        // Two entries cannot start on the same day, so the entry that starts that day takes the club instead.
        if (current?.StartDate == day)
        {
            HttpResponseMessage sameDay = await httpClient.PutAsJsonAsync(
                $"/athletes/{athleteSlug}/clubhistory/{current.ClubHistoryEntryId}",
                new CorrectClubHistoryEntryCommand(clubId, day),
                CancellationToken.None);
            sameDay.EnsureSuccessStatusCode();
            return;
        }

        HttpResponseMessage response = await httpClient.PostAsJsonAsync(
            $"/athletes/{athleteSlug}/clubhistory",
            new AddClubHistoryEntryCommand(clubId, day, HasBoardExemption: true),
            CancellationToken.None);

        if (response.StatusCode != HttpStatusCode.Conflict)
        {
            response.EnsureSuccessStatusCode();
            return;
        }

        ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>(CancellationToken.None);

        if (error?.Code != ErrorCodes.ClubHistorySameClubInARow)
        {
            throw new InvalidOperationException($"Could not give athlete {athleteSlug} club {clubId} on {day}: {error?.Code}");
        }

        // The next entry already has the club; it starts earlier instead.
        AthleteClubHistoryEntryDetails next = entries
            .Where(e => e.StartDate > day)
            .MinBy(e => e.StartDate)!;

        HttpResponseMessage correct = await httpClient.PutAsJsonAsync(
            $"/athletes/{athleteSlug}/clubhistory/{next.ClubHistoryEntryId}",
            new CorrectClubHistoryEntryCommand(clubId, day),
            CancellationToken.None);
        correct.EnsureSuccessStatusCode();
    }

    internal static async Task<List<AthleteClubHistoryEntryDetails>> GetEntriesAsync(HttpClient httpClient, string athleteSlug)
    {
        List<AthleteClubHistoryEntryDetails>? entries = await httpClient.GetFromJsonAsync<List<AthleteClubHistoryEntryDetails>>(
            $"/athletes/{athleteSlug}/clubhistory/entries",
            CancellationToken.None);

        return entries ?? [];
    }
}
