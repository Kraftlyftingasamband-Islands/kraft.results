using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.WeightCategories;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetRegistered;

// The rows of "Skráðir keppendur", one per lifter, with the group each lifter is in. The meet page's schedule lists the
// same rows per group.
internal sealed class RegisteredLifterList(ResultsDbContext dbContext)
{
    private const string Women = "Konur";
    private const string Men = "Karlar";

    internal async Task<List<RegisteredLifterEntry>> RegistrationsAndParticipationsAsync(Meet meet, CancellationToken cancellationToken)
    {
        List<LifterRow> participations = await ParticipationRowsAsync(meet.MeetId, cancellationToken);
        List<LifterRow> registrations = await RegistrationRowsAsync(meet.MeetId, DateOnly.FromDateTime(meet.StartDate), cancellationToken);
        return await ToLiftersAsync(meet, [.. participations, .. registrations], cancellationToken);
    }

    internal async Task<List<RegisteredLifterEntry>> ParticipationsAsync(Meet meet, CancellationToken cancellationToken) =>
        await ToLiftersAsync(meet, await ParticipationRowsAsync(meet.MeetId, cancellationToken), cancellationToken);

    private async Task<List<RegisteredLifterEntry>> ToLiftersAsync(Meet meet, List<LifterRow> rows, CancellationToken cancellationToken)
    {
        Dictionary<(int AthleteId, int WeightCategoryId), MeetRegisteredLifterBestResult> bestResults = await RegisteredLifterBestResults.ReadAsync(
            dbContext,
            meet,
            [.. rows.Select(r => (r.AthleteId, r.WeightCategoryId))],
            cancellationToken);

        return rows
            .Select(r => new RegisteredLifterEntry(r.LiftingGroupId, new MeetRegisteredLifter(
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
                bestResults.GetValueOrDefault((r.AthleteId, r.WeightCategoryId)))))
            .OrderBy(e => e.Lifter.Athlete, StringComparer.Ordinal)
            .ToList();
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
                p.Club != null ? p.Club.LogoImageFilename : null,
                p.LiftingGroupId))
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
                    null,
                    x.Nomination.LiftingGroupId))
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
        string? ClubLogoImageFilename,
        int? LiftingGroupId);
}
