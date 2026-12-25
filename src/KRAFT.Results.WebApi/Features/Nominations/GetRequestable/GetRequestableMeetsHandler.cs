using System.Globalization;

using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetRequestable;

// The meets the caller's own athlete may ask to be registered for, or is told why not (DOMAIN.md § Registration).
internal sealed class GetRequestableMeetsHandler(
    ResultsDbContext dbContext,
    IHttpContextService httpContextService,
    TimeProvider timeProvider)
{
    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    public async Task<Result<IReadOnlyList<RequestableMeet>>> Handle(CancellationToken cancellationToken)
    {
        Result<User> callerResult = await dbContext.GetUserAsync(httpContextService, cancellationToken);

        if (callerResult.IsFailure)
        {
            return callerResult.Error;
        }

        NominationQueries.LinkedAthlete? athlete = await dbContext.GetLinkedAthleteAsync(callerResult.FromResult().UserId, cancellationToken);

        if (athlete is null)
        {
            return NominationErrors.NoLinkedAthlete;
        }

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        DateTime lastOpenStart = today.AddDays(RegistrationDeadlines.RegistrationClosesDaysBefore).ToDateTime(TimeOnly.MinValue);
        int athleteId = athlete.AthleteId;

        // The meets open for registration today (the set "Mitt félag" lists) the lifter has no registration or
        // unanswered request for.
        List<NominationMeetRow> meets = await dbContext.Set<Meet>()
            .Where(m => !m.IsInternational && m.RegistrationOpensOn != null && m.RegistrationOpensOn <= today && m.StartDate >= lastOpenStart)
            .Where(m => !dbContext.Set<Nomination>().Any(n => n.MeetId == m.MeetId && n.AthleteId == athleteId && n.WithdrawnOn == null))
            .Select(m => new NominationMeetRow(
                m.MeetId,
                m.Slug,
                m.Title,
                m.StartDate,
                m.EndDate,
                m.IsChampionship,
                m.IsInternational,
                m.AgeGroups,
                m.RegistrationOpensOn))
            .ToListAsync(cancellationToken);

        Dictionary<int, NominationQueries.SuggestedWeightCategory> suggestions = await dbContext.GetSuggestedWeightCategoriesAsync([athleteId], today, cancellationToken);
        List<RequestableMeet> requestable = [];

        foreach (NominationMeetRow row in meets.OrderBy(m => m.StartDate).ThenBy(m => m.Title, IcelandicOrder))
        {
            NominationMeet meet = row.ToRules();

            if (meet.WindowOn(today) != NominationWindow.Open)
            {
                continue;
            }

            requestable.Add(await ToRequestableAsync(row, meet, athlete, suggestions, cancellationToken));
        }

        return requestable;
    }

    private async Task<RequestableMeet> ToRequestableAsync(
        NominationMeetRow row,
        NominationMeet meet,
        NominationQueries.LinkedAthlete athlete,
        Dictionary<int, NominationQueries.SuggestedWeightCategory> suggestions,
        CancellationToken cancellationToken)
    {
        string? clubTitle = await dbContext.Set<Athlete>()
            .Where(a => a.AthleteId == athlete.AthleteId)
            .WithCurrentClub(meet.StartDate)
            .Select(a => a.Club == null ? null : a.Club.Title)
            .FirstOrDefaultAsync(cancellationToken);

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, [athlete.AthleteId], cancellationToken);
        NominationCheck check = NominationRules.Check(meet, candidates[athlete.AthleteId]);

        // The request dialog asks for a missing kennitala, so it refuses nobody here.
        List<string> refusals = [.. check.Refusals.Where(r => r != NominationErrors.KennitalaMissing).Select(r => r.Code)];

        if (clubTitle is null)
        {
            refusals.Insert(0, NominationErrors.NoClub.Code);
        }

        IReadOnlyList<NominationAgeCategoryOption> options = [];
        NominationQueries.SuggestedWeightCategory? suggestion = null;

        if (refusals.Count == 0)
        {
            NominationClassOptions classOptions = await NominationClassOptions.LoadAsync(dbContext, meet.StartDate, cancellationToken);
            options = classOptions.For(check.EligibleAgeCategorySlugs, athlete.Gender);
            suggestion = suggestions.GetValueOrDefault(athlete.AthleteId);
        }

        return new RequestableMeet(
            row.Slug,
            row.Title,
            meet.StartDate,
            meet.IsChampionship,
            meet.AgeGroups,
            meet.Deadlines.RegistrationCloses,
            clubTitle,
            athlete.HasKennitala,
            refusals,
            check.JoinedOn,
            check.MemberRequiredFrom,
            options,
            suggestion?.WeightCategoryId,
            suggestion?.MeetOn);
    }
}
