using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetRegistered;

// The meet page's "Skráðir keppendur" (DOMAIN.md § Registration vs competitor count).
internal sealed class GetMeetRegisteredLiftersHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    private readonly RegisteredLifterList _list = new(dbContext);

    public async Task<List<MeetRegisteredLifter>?> Handle(string slug, CancellationToken cancellationToken)
    {
        Meet? meet = await dbContext.Set<Meet>()
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Slug == slug, cancellationToken);

        if (meet is null)
        {
            return null;
        }

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        int meetId = meet.MeetId;

        bool hasResults = await dbContext.Set<Participation>()
            .AnyAsync(p => p.MeetId == meetId && p.Attempts.Count > 0, cancellationToken);

        // Registrations become public when registration closes; until then only global admins (KRAFT) see them.
        if (meet.RegistrationWindow.IsOpenOn(today))
        {
            return httpContextService.IsInRole("Admin")
                ? Lifters(await _list.RegistrationsAndParticipationsAsync(meet, cancellationToken))
                : [];
        }

        if (meet.RegistrationWindow.ShowsRegistrationsOn(today, hasResults))
        {
            return Lifters(await _list.RegistrationsAndParticipationsAsync(meet, cancellationToken));
        }

        // Before registration opens, and on a meet that takes no registrations, an upcoming meet lists its
        // participations as its registered lifters.
        bool isUpcoming = DateOnly.FromDateTime(meet.StartDate) > today;

        if (!isUpcoming || meet.WithholdsResultsFrom(httpContextService.IsInRole("Admin"), today))
        {
            return [];
        }

        return Lifters(await _list.ParticipationsAsync(meet, cancellationToken));
    }

    private static List<MeetRegisteredLifter> Lifters(List<RegisteredLifterEntry> entries) => [.. entries.Select(e => e.Lifter)];
}
