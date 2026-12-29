using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.CheckCandidate;

// What "Skrá keppanda" shows a global admin about one lifter: the refusals, the exemption box and the classes.
internal sealed class CheckNominationCandidateHandler(ResultsDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<Result<NominationCandidateCheck>> Handle(string meetSlug, string athleteSlug, CancellationToken cancellationToken)
    {
        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        NominationMeet meet = meetRow.ToRules();

        AthleteRow? athlete = await dbContext.Set<Athlete>()
            .Where(a => a.Slug == athleteSlug)
            .WithCurrentClub(meet.StartDate)
            .Select(x => new AthleteRow(
                x.Athlete.AthleteId,
                x.Athlete.Slug,
                x.Athlete.Firstname + " " + x.Athlete.Lastname,
                x.Athlete.Gender,
                x.Club == null ? null : x.Club.Title))
            .FirstOrDefaultAsync(cancellationToken);

        if (athlete is null)
        {
            return AthleteErrors.AthleteNotFound;
        }

        Dictionary<int, NominationCandidate> candidates = await dbContext.GetCandidatesAsync(meet.MeetId, [athlete.AthleteId], cancellationToken);
        NominationCheck check = NominationRules.Check(meet, candidates[athlete.AthleteId]);
        bool blocked = check.RefusalsForGlobalAdmin(hasBoardExemption: true).Count > 0;
        NominationClassOptions classOptions = await NominationClassOptions.LoadAsync(dbContext, meet.StartDate, cancellationToken);
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        Dictionary<int, NominationQueries.SuggestedWeightCategory> suggestions = blocked
            ? []
            : await dbContext.GetSuggestedWeightCategoriesAsync([athlete.AthleteId], today, cancellationToken);

        return new NominationCandidateCheck(
            athlete.Slug,
            athlete.Name,
            athlete.ClubTitle,
            [.. check.RefusalsForGlobalAdmin(hasBoardExemption: false).Select(e => e.Code)],
            !blocked && check.NeedsBoardExemption,
            check.JoinedOn,
            check.MemberRequiredFrom,
            blocked ? [] : classOptions.For(check.EligibleAgeCategorySlugs, athlete.Gender),
            suggestions.TryGetValue(athlete.AthleteId, out NominationQueries.SuggestedWeightCategory? suggestion) ? suggestion.WeightCategoryId : null);
    }

    private sealed record class AthleteRow(int AthleteId, string Slug, string Name, Gender Gender, string? ClubTitle);
}
