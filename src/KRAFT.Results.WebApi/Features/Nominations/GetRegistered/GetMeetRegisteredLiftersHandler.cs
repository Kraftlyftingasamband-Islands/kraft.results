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
    private const string Women = "Konur";
    private const string Men = "Karlar";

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
                ? await RegistrationsAndParticipationsAsync(meet, cancellationToken)
                : [];
        }

        if (meet.RegistrationWindow.ShowsRegistrationsOn(today, hasResults))
        {
            return await RegistrationsAndParticipationsAsync(meet, cancellationToken);
        }

        // Before registration opens, and on a meet that takes no registrations, an upcoming meet lists its
        // participations as its registered lifters.
        bool isUpcoming = DateOnly.FromDateTime(meet.StartDate) > today;

        if (!isUpcoming || meet.WithholdsResultsFrom(httpContextService.IsInRole("Admin"), today))
        {
            return [];
        }

        return await ToLiftersAsync(meet, await ParticipationRowsAsync(meetId, cancellationToken), cancellationToken);
    }

    private async Task<List<MeetRegisteredLifter>> ToLiftersAsync(Meet meet, List<LifterRow> rows, CancellationToken cancellationToken)
    {
        Dictionary<(int AthleteId, int WeightCategoryId), MeetRegisteredLifterBestResult> bestResults = await RegisteredLifterBestResults.ReadAsync(
            dbContext,
            meet,
            [.. rows.Select(r => (r.AthleteId, r.WeightCategoryId))],
            cancellationToken);

        return rows
            .Select(r => new MeetRegisteredLifter(
                r.Name,
                r.Slug,
                r.Gender == Gender.Female ? Women : Men,
                r.DateOfBirth?.Year ?? 0,
                r.AgeCategorySlug is { Length: > 0 } ageCategorySlug ? ageCategorySlug.ToAgeCategoryLabel(r.Gender.Value) : string.Empty,
                r.AgeCategorySlug ?? string.Empty,
                r.WeightCategory,
                r.WeightCategoryMaxWeight,
                r.Club ?? string.Empty,
                r.ClubLogoImageFilename,
                r.Country.ToParticipationCountry(),
                bestResults.GetValueOrDefault((r.AthleteId, r.WeightCategoryId))))
            .OrderBy(l => l.Athlete, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<List<MeetRegisteredLifter>> RegistrationsAndParticipationsAsync(Meet meet, CancellationToken cancellationToken)
    {
        List<LifterRow> participations = await ParticipationRowsAsync(meet.MeetId, cancellationToken);
        List<LifterRow> registrations = await RegistrationRowsAsync(meet.MeetId, DateOnly.FromDateTime(meet.StartDate), cancellationToken);
        return await ToLiftersAsync(meet, [.. participations, .. registrations], cancellationToken);
    }

    // A lifter with a participation is listed by it: its class comes from body weight and its club is the one results use.
    private Task<List<LifterRow>> ParticipationRowsAsync(int meetId, CancellationToken cancellationToken) =>
        dbContext.Set<Participation>()
            .Where(p => p.MeetId == meetId)
            .Select(p => new LifterRow(
                p.Athlete.AthleteId,
                p.Athlete.Firstname + " " + p.Athlete.Lastname,
                p.Athlete.Slug,
                p.Athlete.Gender,
                p.Athlete.DateOfBirth,
                p.Athlete.Country,
                p.AgeCategory.TitleShort != null ? p.AgeCategory.Slug : null,
                p.WeightCategoryId,
                p.WeightCategory.Title,
                p.WeightCategory.MaxWeight,
                p.Club != null ? p.Club.TitleShort : null,
                p.Club != null ? p.Club.LogoImageFilename : null))
            .ToListAsync(cancellationToken);

    // Registrations store no club; it is the one the lifter's history gives on the meet's start date.
    private async Task<List<LifterRow>> RegistrationRowsAsync(int meetId, DateOnly meetDate, CancellationToken cancellationToken)
    {
        List<LifterRow> rows = await dbContext.ActiveNominations()
            .Where(n => n.MeetId == meetId)
            .Where(n => !dbContext.Set<Participation>().Any(p => p.MeetId == meetId && p.AthleteId == n.AthleteId))
            .Join(dbContext.Set<Athlete>(), n => n.AthleteId, a => a.AthleteId, (n, a) => new { Nomination = n, Athlete = a })
            .Join(dbContext.Set<AgeCategory>(), x => x.Nomination.AgeCategoryId, c => c.AgeCategoryId, (x, c) => new { x.Nomination, x.Athlete, AgeCategory = c })
            .Join(
                dbContext.Set<WeightCategory>(),
                x => x.Nomination.WeightCategoryId,
                w => w.WeightCategoryId,
                (x, w) => new LifterRow(
                    x.Athlete.AthleteId,
                    x.Athlete.Firstname + " " + x.Athlete.Lastname,
                    x.Athlete.Slug,
                    x.Athlete.Gender,
                    x.Athlete.DateOfBirth,
                    x.Athlete.Country,
                    x.AgeCategory.Slug,
                    w.WeightCategoryId,
                    w.Title,
                    w.MaxWeight,
                    null,
                    null))
            .ToListAsync(cancellationToken);

        List<int> athleteIds = [.. rows.Select(r => r.AthleteId)];

        Dictionary<int, (string? Title, string? LogoImageFilename)> clubs = await dbContext.Set<Athlete>()
            .Where(a => athleteIds.Contains(a.AthleteId))
            .WithCurrentClub(meetDate)
            .Select(a => new
            {
                a.Athlete.AthleteId,
                Club = a.Club == null ? null : a.Club.TitleShort,
                LogoImageFilename = a.Club == null ? null : a.Club.LogoImageFilename,
            })
            .ToDictionaryAsync(a => a.AthleteId, a => (a.Club, a.LogoImageFilename), cancellationToken);

        return [.. rows.Select(r => r with { Club = clubs[r.AthleteId].Title, ClubLogoImageFilename = clubs[r.AthleteId].LogoImageFilename })];
    }

    private sealed record class LifterRow(
        int AthleteId,
        string Name,
        string Slug,
        Gender Gender,
        DateOnly? DateOfBirth,
        Country Country,
        string? AgeCategorySlug,
        int WeightCategoryId,
        string WeightCategory,
        decimal WeightCategoryMaxWeight,
        string? Club,
        string? ClubLogoImageFilename);
}
