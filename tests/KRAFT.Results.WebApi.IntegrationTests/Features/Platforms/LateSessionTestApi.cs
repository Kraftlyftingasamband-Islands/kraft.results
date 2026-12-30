using System.Net.Http.Json;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.WebApi.IntegrationTests.Collections;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Platforms;

// A meet ongoing today with two sessions of one lifter each. Session 1, weighed in from 9:00, starts at 11:00 on platform
// 1 and is expected to end at 12:10; session 2 is announced to start at 12:30.
internal static class LateSessionTestApi
{
    internal static async Task<(string Meet, List<LiveLifter> Lifters)> RunningMeetAsync(HttpClient admin, HttpClient meetOperator, int secondSessionPlatform)
    {
        (string meet, List<LiveLifter> lifters) = await LivePlatformTestApi.RunningMeetAsync(admin, meetOperator, [[100m, 60m, 120m], [80m, 50m, 100m]], groups: 2);
        MeetPreparation preparation = await PreparationTestApi.ReadAsync(meetOperator, meet);
        PreparationGroup second = preparation.Sessions[0].Groups[1];
        int platformId = secondSessionPlatform == 1 ? second.PlatformId : await PreparationTestApi.AddPlatformAsync(meetOperator, meet);
        (await PreparationTestApi.ChangeGroupAsync(meetOperator, meet, second.GroupId, platformId, sessionId: null)).EnsureSuccessStatusCode();
        MeetPreparation moved = await PreparationTestApi.ReadAsync(meetOperator, meet);
        DateOnly day = moved.Days[0];
        (await PreparationTestApi.ChangeSessionAsync(meetOperator, meet, moved.Sessions[0].SessionId, day, new TimeOnly(9, 0))).EnsureSuccessStatusCode();
        (await PreparationTestApi.ChangeSessionAsync(meetOperator, meet, moved.Sessions[1].SessionId, day, new TimeOnly(10, 30))).EnsureSuccessStatusCode();

        return (meet, lifters);
    }

    internal static DateTime Today(int hour, int minute) =>
        DateOnly.FromDateTime(DateTime.UtcNow).ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Utc);

    // A client of a server whose clock stands at the given time.
    internal static WebApplicationFactory<Program> FactoryAt(CollectionFixture fixture, DateTime now)
    {
        ManualTimeProvider clock = new();
        clock.Advance(new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)) - clock.GetUtcNow());

        return fixture.Factory!.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, options => { });
        }));
    }

    // Marks the next lifts of platform 1 good, judged at the given time.
    internal static async Task MarkAtAsync(CollectionFixture fixture, HttpClient meetOperator, string meet, int times, DateTime now)
    {
        await using WebApplicationFactory<Program> factory = FactoryAt(fixture, now);
        using HttpClient client = factory.CreateClient();

        for (int i = 0; i < times; i++)
        {
            PlatformState state = (await meetOperator.GetFromJsonAsync<PlatformState>($"/meets/{meet}/platforms/1/", CancellationToken.None))!;
            MarkLiftCommand command = new(state.Current!.ParticipationId, state.Position!.Discipline, state.Position.Round, Good: true);
            (await client.PostAsJsonAsync($"/meets/{meet}/platforms/1/marks", command, CancellationToken.None)).EnsureSuccessStatusCode();
        }
    }
}
