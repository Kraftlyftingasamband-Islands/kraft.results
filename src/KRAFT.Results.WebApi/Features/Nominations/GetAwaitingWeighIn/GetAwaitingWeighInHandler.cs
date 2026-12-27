using System.Globalization;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Nominations;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Services;
using KRAFT.Results.WebApi.ValueObjects;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Nominations.GetAwaitingWeighIn;

// "Bíða vigtunar" on the results entry page: active registrations with no participation attached (DOMAIN.md § Results
// entry). It lists them however long after the meet, since results are often typed days later.
internal sealed class GetAwaitingWeighInHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    private const string NoClub = "Ekkert félag";

    private static readonly StringComparer IcelandicOrder = StringComparer.Create(new CultureInfo("is-IS"), ignoreCase: true);

    public async Task<Result<List<AwaitingWeighInLifter>>> Handle(string meetSlug, CancellationToken cancellationToken)
    {
        NominationMeetRow? meetRow = await dbContext.GetNominationMeetAsync(meetSlug, cancellationToken);

        if (meetRow is null)
        {
            return MeetErrors.MeetNotFound;
        }

        Result<MeetOperatorAccess> access = MeetOperatorAccess.ForMeet(httpContextService, meetRow.Days, timeProvider);

        if (access.IsFailure)
        {
            return access.Error;
        }

        List<NominationRegistrationRow> registered = await dbContext.GetRegistrationRowsAsync(meetRow.MeetId, athleteIds: null, cancellationToken);
        List<NominationRegistrationRow> waiting = registered.Where(r => !r.HasParticipation).ToList();

        List<int> athleteIds = [.. waiting.Select(r => r.AthleteId)];

        Dictionary<int, LifterRow> lifterById = await dbContext.Set<Athlete>()
            .Where(a => athleteIds.Contains(a.AthleteId))
            .WithCurrentClub(DateOnly.FromDateTime(meetRow.StartDate))
            .Select(x => new LifterRow(
                x.Athlete.AthleteId,
                x.Athlete.Slug,
                x.Athlete.Firstname + " " + x.Athlete.Lastname,
                x.Athlete.Gender,
                x.Club == null ? null : x.Club.Title))
            .ToDictionaryAsync(l => l.AthleteId, cancellationToken);

        return waiting
            .Select(r => (Row: r, Lifter: lifterById[r.AthleteId]))
            .OrderBy(x => x.Lifter.Name, IcelandicOrder)
            .Select(x => new AwaitingWeighInLifter(
                x.Lifter.Slug,
                x.Lifter.Name,
                x.Row.AgeCategorySlug,
                x.Row.AgeCategorySlug.ToAgeCategoryLabel(x.Lifter.Gender.Value),
                x.Row.WeightCategoryId,
                x.Row.WeightCategory,
                x.Lifter.ClubTitle ?? NoClub))
            .ToList();
    }

    private sealed record class LifterRow(int AthleteId, string Slug, string Name, Gender Gender, string? ClubTitle);
}
