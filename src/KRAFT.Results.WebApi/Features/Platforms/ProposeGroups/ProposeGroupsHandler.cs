using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.Claims;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Nominations.GetRegistered;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Platforms.ProposeGroups;

// "Stinga upp á hollum": replaces the meet's groups with the proposal, all on the first platform in the first part of
// the day (DOMAIN.md § Groups and platforms). Platforms stay.
internal sealed class ProposeGroupsHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    public async Task<Result> Handle(string slug, CancellationToken cancellationToken)
    {
        Result<PreparationMeet> meetResult = await PreparationMeet.FindAsync(dbContext, httpContextService, timeProvider, slug, cancellationToken);

        if (meetResult.IsFailure)
        {
            return meetResult.Error;
        }

        PreparationMeet meet = meetResult.FromResult();

        if (meet.IsRegistrationOpenOn(DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)))
        {
            return PreparationErrors.RegistrationOpen;
        }

        return await SerializableTransaction.RunAsync(
            dbContext,
            PreparationErrors.Changed,
            () => ProposeAsync(meet, cancellationToken),
            cancellationToken);
    }

    private async Task<Result> ProposeAsync(PreparationMeet meet, CancellationToken cancellationToken)
    {
        List<PreparationLifterRow> lifters = await PreparationLifters.ReadAsync(dbContext, meet.MeetId, cancellationToken);

        Dictionary<(int AthleteId, int WeightCategoryId), MeetRegisteredLifterBestResult> bestResults = await RegisteredLifterBestResults.ReadAsync(
            dbContext,
            meet.Meet,
            [.. lifters.Select(l => (l.AthleteId, l.Class.WeightCategoryId))],
            cancellationToken);

        List<ProposalLifter> proposalLifters = lifters
            .Select(l => new ProposalLifter(l.AthleteId, l.Name, l.Class, ProposalLifter.CurrentResultOf(bestResults.GetValueOrDefault((l.AthleteId, l.Class.WeightCategoryId)))))
            .ToList();

        IReadOnlyList<IReadOnlyList<int>> proposal = GroupProposal.Propose(proposalLifters, meet.MaxGroupSize);

        await dbContext.Set<Nomination>()
            .Where(n => n.MeetId == meet.MeetId && n.LiftingGroupId != null)
            .ExecuteUpdateAsync(n => n.SetProperty(x => x.LiftingGroupId, (int?)null), cancellationToken);

        await dbContext.Set<Participation>()
            .Where(p => p.MeetId == meet.MeetId && p.LiftingGroupId != null)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.LiftingGroupId, (int?)null), cancellationToken);

        await dbContext.Set<LiftingGroup>()
            .Where(g => g.MeetId == meet.MeetId)
            .ExecuteDeleteAsync(cancellationToken);

        Platform? platform = await dbContext.Set<Platform>()
            .Where(p => p.MeetId == meet.MeetId)
            .OrderBy(p => p.Number)
            .FirstOrDefaultAsync(cancellationToken);

        if (platform is null)
        {
            platform = Platform.Create(meet.MeetId, number: 1);
            dbContext.Set<Platform>().Add(platform);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        List<LiftingGroup> groups = [.. proposal.Select((_, i) => LiftingGroup.Create(meet.MeetId, platform.PlatformId, i + 1))];
        dbContext.Set<LiftingGroup>().AddRange(groups);
        await dbContext.SaveChangesAsync(cancellationToken);

        PreparationEntities entities = await PreparationEntities.LoadAsync(dbContext, meet.MeetId, athleteIds: null, cancellationToken);

        for (int i = 0; i < proposal.Count; i++)
        {
            foreach (int athleteId in proposal[i])
            {
                entities.PlaceIn(athleteId, groups[i].LiftingGroupId);
            }
        }

        await meet.TouchScheduleAsync(dbContext, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
